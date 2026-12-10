import { test, expect, type Page } from "@playwright/test";
import { LabServer } from "./backend.js";
import { enableRecovery } from "./recovery-test-support.js";

const approvalTest = test.extend<{ server: LabServer }>({
  server: async ({ request }, use) => {
    const server = new LabServer();
    await server.start();
    try {
      await enableRecovery(request, server);
      await use(server);
    } finally {
      await server.stop();
    }
  },
});

const recoveryPath = "/api/recovery/juniper";

approvalTest("a partner callback invalidates an earlier operator approval", async ({ page, server }) => {
  await openComparison(page, server);
  const approval = await approve(page, "JUN-201");
  expect(approval.eventId).toBeNull();
  expect(await timeline(page, server, "JUN-201")).toMatchObject({
    booking: { status: "Pending" }, confirmationCount: 0, events: [],
  });

  const callback = await deliverConfirmation(page, server, "JUN-201");
  await expect.poll(async () => (await timeline(page, server, "JUN-201")).booking.status).toBe("Confirmed");

  const applyResponse = page.waitForResponse(response => new URL(response.url()).pathname === `${recoveryPath}/approvals/${approval.id}/apply`);
  const review = page.getByRole("region", { name: "Recovery review for JUN-201" });
  await review.getByRole("button", { name: "Apply approved repair" }).click();
  expect((await applyResponse).status()).toBe(409);
  await expect(review.getByRole("alert")).toBeVisible();
  await expect(review.getByText("Stale", { exact: true })).toBeVisible();
  await expect(review.getByRole("button", { name: "Apply approved repair" })).toHaveCount(0);

  const finalTimeline = await timeline(page, server, "JUN-201");
  expect(finalTimeline.confirmationCount).toBe(1);
  expect(finalTimeline.events.map((event: { id: string }) => event.id)).toEqual([callback.eventId]);
});

approvalTest("an approved repair confirms once even if the partner callback arrives later", async ({ page, server }) => {
  const cedar = "/api/support/cedar/CED-204";
  const before = await read(page, server, cedar);
  const rollout = await read(page, server, "/api/rollout");
  await openComparison(page, server);
  const approval = await approve(page, "JUN-202");
  expect(await timeline(page, server, "JUN-202")).toMatchObject({
    booking: { status: "Pending" }, confirmationCount: 0, events: [],
  });

  const review = page.getByRole("region", { name: "Recovery review for JUN-202" });
  const applyResponse = page.waitForResponse(response => new URL(response.url()).pathname === `${recoveryPath}/approvals/${approval.id}/apply`);
  await review.getByRole("button", { name: "Apply approved repair" }).click();
  const applied = await applyResponse;
  expect(applied.ok()).toBeTruthy();
  const queued = await applied.json();
  expect(queued).toMatchObject({ id: approval.id, reference: "JUN-202", status: "Queued", eventId: expect.any(String) });

  const refresh = review.getByRole("button", { name: "Refresh approval" });
  await expect.poll(async () => {
    const refreshed = page.waitForResponse(response => new URL(response.url()).pathname === `${recoveryPath}/approvals/${approval.id}`
      && response.request().method() === "GET");
    await refresh.click();
    return (await (await refreshed).json()).attemptOutcome;
  }).toBe("Applied");
  await expect(review.getByText("Applied", { exact: true })).toBeVisible();
  await expect(review).toContainText(queued.eventId);

  const bookingPath = "/api/bookings/juniper/JUN-202";
  const confirmed = await read(page, server, bookingPath);
  expect(confirmed).toMatchObject({ status: "Confirmed", confirmedAt: expect.any(String) });
  await expect(page.getByRole("table", { name: "Booking comparison" }).getByRole("row", { name: /JUN-202/ })).toContainText("Already confirmed");
  const callback = await deliverConfirmation(page, server, "JUN-202");
  await expect.poll(async () => (await timeline(page, server, "JUN-202")).events.find((event: { id: string }) => event.id === callback.eventId)
    ?.attempts[0]?.outcome).toBe("AlreadyApplied");
  expect(await read(page, server, bookingPath)).toEqual(confirmed);
  expect(await timeline(page, server, "JUN-202")).toMatchObject({ confirmationCount: 1 });
  expect(await read(page, server, cedar)).toEqual(before);
  expect(await read(page, server, "/api/rollout")).toEqual(rollout);
});

async function openComparison(page: Page, server: LabServer) {
  await page.goto(`${server.origin}/#recovery`);
  await page.getByRole("button", { name: "Compare bookings" }).click();
}

async function approve(page: Page, reference: string) {
  const row = page.getByRole("table", { name: "Booking comparison" }).getByRole("row", { name: new RegExp(reference) });
  await row.getByRole("button", { name: "Review recovery" }).click({ timeout: 4_000 });
  const review = page.getByRole("region", { name: `Recovery review for ${reference}` });
  await expect(review).toContainText(`PARTNER-${reference}`);
  await expect(review.getByRole("button", { name: "Apply approved repair" })).toHaveCount(0);
  const approvalResponse = page.waitForResponse(response => new URL(response.url()).pathname === `${recoveryPath}/approvals`);
  await review.getByRole("button", { name: "Approve repair" }).click();
  const response = await approvalResponse;
  expect(response.ok()).toBeTruthy();
  const approval = await response.json();
  expect(approval).toMatchObject({ reference, status: "Approved", attemptId: null });
  await expect(review.getByText("Approved", { exact: true })).toBeVisible();
  return approval;
}

async function deliverConfirmation(page: Page, server: LabServer, reference: string) {
  const response = await page.request.post(server.origin + "/api/partner/callback", {
    data: { accountId: "juniper", bookingReference: reference, partnerEventId: `LATE-${reference}`, status: "CONFIRMED" },
  });
  expect(response.status()).toBe(202);
  return await response.json();
}

function timeline(page: Page, server: LabServer, reference: string) {
  return read(page, server, `/api/support/juniper/${reference}`);
}

async function read(page: Page, server: LabServer, path: string) {
  const response = await page.request.get(server.origin + path);
  expect(response.ok(), path).toBeTruthy();
  return await response.json();
}
