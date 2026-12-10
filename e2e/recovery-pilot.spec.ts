import { test, expect, type Page } from "@playwright/test";
import { LabServer } from "./backend.js";

const pilotTest = test.extend<{ server: LabServer }>({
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

const recoveryPath = "/api/recovery/juniper";
const operator = { "X-Pilot-Role": "operator" };

pilotTest("Juniper's recovery pilot requires UAT and pauses new approvals while the customer can retest the completed repair", async ({ page, server }) => {
  const cedarPath = "/api/support/cedar/CED-204";
  const rolloutBefore = await read(page, server, "/api/rollout");
  const cedarBefore = await read(page, server, cedarPath);
  await page.goto(`${server.origin}/#recovery`);
  const pilot = page.getByRole("region", { name: "Recovery pilot" });
  const pilotStatus = pilot.getByRole("status");
  await expect(pilotStatus).toHaveText("Disabled", { timeout: 4_000 });
  const activate = pilot.getByRole("button", { name: "Activate recovery for Juniper" });
  await expect(activate).toBeDisabled();
  const earlyActivation = await page.request.post(server.origin + `${recoveryPath}/pilot/activate`, {
    data: { uatRunId: 1 }, headers: operator,
  });
  expect(earlyActivation.status()).toBe(409);

  const compare = page.getByRole("button", { name: "Compare bookings" });
  await compare.click();
  const comparison = page.getByRole("table", { name: "Booking comparison" });
  const incident = comparison.getByRole("row", { name: /JUN-201/ });
  await expect(incident).toContainText("Missing callback");
  await incident.getByRole("button", { name: "Review recovery" }).click();
  const review = page.getByRole("region", { name: "Recovery review for JUN-201" });
  const approve = review.getByRole("button", { name: "Approve repair" });
  await expect(approve).toBeDisabled();

  await pilot.getByRole("button", { name: "Run recovery UAT" }).click();
  await expect(pilot.getByText("Passed", { exact: true })).toBeVisible();
  await expect(pilot.getByRole("table", { name: "Recovery UAT results" }).getByRole("row", { name: /Pass/ }).first()).toBeVisible();
  await expect(approve).toBeDisabled();
  await activate.click();
  await expect(pilotStatus).toHaveText("Active");
  await expect(approve).toBeEnabled();
  await approve.click();
  await review.getByRole("button", { name: "Apply approved repair" }).click();
  const refresh = review.getByRole("button", { name: "Refresh approval" });
  const applied = review.getByText("Applied", { exact: true });
  await expect.poll(async () => {
    await refresh.click();
    return await applied.count();
  }).toBe(1);

  const resolvedPath = "/api/support/juniper/JUN-201";
  const repaired = await read(page, server, resolvedPath);
  expect(repaired).toMatchObject({ booking: { status: "Confirmed", confirmedAt: expect.any(String) }, confirmationCount: 1 });
  const handover = review.getByRole("region", { name: "Customer handover" });
  await expect(handover).toHaveCount(0);
  await pilot.getByRole("button", { name: "Pause recovery" }).click();
  await expect(pilotStatus).toHaveText("Paused");
  const history = pilot.getByRole("table", { name: "Recovery pilot history" });
  await expect(history.getByRole("row", { name: /Activated/ })).toBeVisible();
  await expect(history.getByRole("row", { name: /Paused/ })).toBeVisible();
  await refresh.click();
  await expect(applied).toBeVisible();
  await review.getByRole("button", { name: "Verify booking for handover" }).click();
  await expect(handover).toContainText("JUN-201");
  await expect(handover).toContainText("Confirmed");
  await expect(handover.locator("time")).toHaveAttribute("datetime", repaired.booking.confirmedAt);

  const fresh = page.waitForResponse(response => new URL(response.url()).pathname === `${recoveryPath}/comparison`);
  await compare.click();
  const reviewed = (await (await fresh).json()).rows.find((row: { reference: string }) => row.reference === "JUN-202");
  await comparison.getByRole("row", { name: /JUN-202/ }).getByRole("button", { name: "Review recovery" }).click();
  await expect(page.getByRole("region", { name: "Recovery review for JUN-202" }).getByRole("button", { name: "Approve repair" })).toBeDisabled();
  const denied = await page.request.post(server.origin + `${recoveryPath}/approvals`, {
    data: { reference: reviewed.reference, reviewToken: reviewed.reviewToken }, headers: operator,
  });
  expect(denied.status()).toBe(409);
  const batch = page.getByRole("region", { name: "Recovery batch" });
  await batch.getByRole("button", { name: "Review batch" }).click();
  await expect(batch.getByRole("button", { name: "Approve batch and pause after first" })).toBeDisabled();
  await expect(batch.getByRole("button", { name: "Load last batch" })).toBeEnabled();
  expect(await read(page, server, resolvedPath)).toEqual(repaired);
  expect(await read(page, server, cedarPath)).toEqual(cedarBefore);
  expect(await read(page, server, "/api/rollout")).toEqual(rolloutBefore);
  const cedarPilot = await page.request.get(server.origin + "/api/recovery/cedar/pilot");
  expect(cedarPilot.status()).toBe(404);

  await page.getByRole("link", { name: "Booking status" }).click();
  await page.getByLabel("Booking reference").fill("JUN-201");
  await page.getByRole("button", { name: "Check booking status" }).click();
  const booking = page.getByRole("region", { name: "Booking JUN-201" });
  await expect(booking.getByRole("status")).toHaveText("Confirmed");
  await expect(booking.locator("time")).toHaveAttribute("datetime", repaired.booking.confirmedAt);
});

async function read(page: Page, server: LabServer, path: string) {
  const response = await page.request.get(server.origin + path);
  expect(response.ok(), path).toBeTruthy();
  return await response.json();
}
