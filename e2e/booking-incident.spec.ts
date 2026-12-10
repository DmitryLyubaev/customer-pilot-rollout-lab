import { test, expect, type Page } from "@playwright/test";
import { LabServer } from "./backend.js";

const incidentTest = test.extend<{ server: LabServer }>({
  server: async ({}, use) => {
    const server = new LabServer();
    await server.start();
    try {
      await use(server);
    } finally {
      await server.stop();
    }
  },
});

async function read(page: Page, path: string) {
  const response = await page.request.get(path);
  expect(response.ok()).toBeTruthy();
  return await response.json();
}

incidentTest("support replays the original BOOKED event and resolves Juniper's Pending report", async ({ page, server, context }) => {
  await page.goto(server.origin);
  await page.getByLabel("Time basis").selectOption("Local");
  await page.getByRole("button", { name: "Save new revision" }).click();
  await page.getByRole("button", { name: "Run acceptance" }).click();
  await expect(page.getByTestId("acceptance-state")).toHaveText("Passed");
  const acceptedRevision = await page.getByTestId("candidate-revision").innerText();
  await page.getByRole("button", { name: "Activate for Juniper" }).click();
  const rules = page.getByRole("table", { name: "Active rules" });
  await expect(rules.getByRole("row", { name: /Juniper Field Services/ })).toContainText(acceptedRevision);
  await expect(rules.getByRole("row", { name: /Cedar Service Desk/ })).toContainText("r1");

  const cedarPath = "/api/support/cedar/CED-204";
  const rolloutPath = "/api/rollout";
  const cedarBefore = await read(page, server.origin + cedarPath);
  const rolloutBefore = await read(page, server.origin + rolloutPath);
  expect(cedarBefore.booking).toMatchObject({ status: "Confirmed", activeRevision: 1 });

  await page.getByRole("link", { name: "Booking status" }).click();
  await page.getByLabel("Account").selectOption("juniper");
  await page.getByLabel("Booking reference").fill("JUN-104");
  const check = page.getByRole("button", { name: "Check booking status" });
  const booking = page.getByRole("region", { name: "Booking JUN-104" });
  await check.click();
  await expect(booking.getByRole("status")).toHaveText("Pending");

  const support = await context.newPage();
  await support.goto(server.origin);
  await support.getByRole("link", { name: "Support timeline" }).click();
  await support.getByLabel("Account").selectOption("juniper");
  await support.getByLabel("Booking reference").fill("JUN-104");
  await support.getByRole("button", { name: "Search timeline" }).click();
  const timeline = support.getByRole("region", { name: "Timeline for JUN-104" });
  const fixMapping = timeline.getByRole("button", { name: "Fix BOOKED mapping" });
  await expect(fixMapping).toBeDisabled();
  const accepted = support.waitForResponse(response => new URL(response.url()).pathname === "/api/partner/callback"
    && response.request().method() === "POST");
  await timeline.getByRole("button", { name: "Send BOOKED callback" }).click();
  const callback = await accepted;
  expect(callback.status()).toBe(202);
  const receipt = await callback.json();
  expect(receipt.duplicate).toBe(false);
  expect(receipt.eventId).toBeTruthy();
  await expect(timeline.getByRole("status")).toContainText("accepted for processing");

  const refresh = timeline.getByRole("button", { name: "Refresh timeline" });
  const event = timeline.getByRole("article", { name: "DEMO-JUN-104-BOOKED" });
  const attempts = event.getByRole("table", { name: "Processing attempts" });
  const delivery = attempts.getByRole("row", { name: /Delivery/ });
  await expect.poll(async () => {
    await refresh.click();
    return await delivery.count() ? await delivery.innerText() : "";
  }).toContain("UNMAPPED_STATUS");
  await expect(delivery).toContainText("Failed");
  await expect(event).toContainText(receipt.eventId);
  await expect(timeline.getByTestId("confirmation-count")).toHaveText("0");
  await check.click();
  await expect(booking.getByRole("status")).toHaveText("Pending");

  const unauthorised = await page.request.post(server.origin + "/api/support/juniper/JUN-104/mapping");
  expect(unauthorised.status()).toBe(403);
  await fixMapping.click();
  await expect(timeline.getByTestId("mapping-state")).toHaveText("BOOKED mapped");
  const replay = support.waitForResponse(response => new URL(response.url()).pathname.endsWith(`/events/${receipt.eventId}/replay`)
    && response.request().method() === "POST");
  await event.getByRole("button", { name: "Replay original event" }).click();
  const replayResponse = await replay;
  expect(replayResponse.status()).toBe(202);
  expect(await replayResponse.json()).toMatchObject({ eventId: receipt.eventId });

  const replayAttempt = attempts.getByRole("row", { name: /Replay/ });
  await expect.poll(async () => {
    await refresh.click();
    return await replayAttempt.count() ? await replayAttempt.innerText() : "";
  }).toContain("Applied");
  await expect(delivery).toContainText("UNMAPPED_STATUS");
  await expect(event).toContainText(receipt.eventId);
  await expect(timeline.getByRole("article")).toHaveCount(1);
  await expect(timeline.getByTestId("confirmation-count")).toHaveText("1");

  await expect(booking.getByRole("status")).toHaveText("Pending");
  await check.click();
  await expect(booking.getByRole("status")).toHaveText("Confirmed");
  await expect(booking.locator("time")).toHaveAttribute("datetime", /T/);

  await server.stop();
  await server.start();
  await support.goto(server.origin + "/#support");
  await support.getByRole("button", { name: "Search timeline" }).click();
  await expect(delivery).toContainText("UNMAPPED_STATUS");
  await expect(replayAttempt).toContainText("Applied");
  await expect(event).toContainText(receipt.eventId);
  await expect(timeline.getByTestId("confirmation-count")).toHaveText("1");

  await event.getByRole("button", { name: "Replay original event" }).click();
  const repeatReplay = attempts.getByRole("row").filter({ hasText: "Already applied" });
  await expect.poll(async () => {
    await refresh.click();
    return await repeatReplay.count();
  }).toBe(1);
  await expect(attempts.getByRole("row", { name: /Replay/ })).toHaveCount(2);
  await expect(timeline.getByRole("article")).toHaveCount(1);
  await expect(timeline.getByTestId("confirmation-count")).toHaveText("1");
  expect(await read(page, server.origin + cedarPath)).toEqual(cedarBefore);
  expect(await read(page, server.origin + rolloutPath)).toEqual(rolloutBefore);
});
