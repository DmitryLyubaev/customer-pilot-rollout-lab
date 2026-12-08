import { test, expect, type Page } from "@playwright/test";
import { LabServer } from "./backend.js";

const labTest = test.extend<{ server: LabServer }>({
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

const acceptance = (page: Page) => page.getByRole("table", { name: "Acceptance results" });
const accounts = (page: Page) => page.getByRole("table", { name: "Active rules" });
const history = (page: Page) => page.getByRole("table", { name: "Rollout history" });
const activate = (page: Page) => page.getByRole("button", { name: "Activate for Juniper" });

async function rolloutState(page: Page, server: LabServer) {
  const response = await page.request.get(server.origin + "/api/rollout");
  expect(response.ok()).toBeTruthy();
  return await response.json();
}

async function saveLocalCandidate(page: Page, cutoff: string) {
  await page.getByLabel("Time basis").selectOption("Local");
  await page.getByLabel("Cutoff", { exact: true }).fill(cutoff);
  await page.getByRole("button", { name: "Save new revision" }).click();
  await expect(page.getByTestId("acceptance-state")).toHaveText("Not tested");
}

labTest("UTC candidate fails the 14:00 local boundary and direct activation is denied", async ({ page, server }) => {
  await page.goto(server.origin);
  await page.getByRole("button", { name: "Run acceptance" }).click();
  await expect(page.getByTestId("acceptance-state")).toHaveText("Failed");
  const boundary = acceptance(page).getByRole("row").filter({ hasText: "Sydney 14:00 (December)" });
  await expect(boundary.locator("td")).toHaveText(["Sydney 14:00 (December)", "Closed", "Eligible", "Fail"]);
  await expect(activate(page)).toBeDisabled();

  const state = await rolloutState(page, server);
  const denied = await page.request.post(server.origin + "/api/rollout/activate", {
    data: { revisionId: state.candidate.id, acceptanceRunId: state.latestRun.id },
  });
  expect(denied.status()).toBe(409);
  const unchanged = await rolloutState(page, server);
  expect(unchanged.history).toEqual([]);
  expect(unchanged.accounts.map((account: { activeRevision: number }) => account.activeRevision)).toEqual([1, 1]);
});

labTest("approved revision is scoped to Juniper, survives restart, and rolls back with history", async ({ page, server }) => {
  await page.goto(server.origin);
  await saveLocalCandidate(page, "14:00");
  await page.getByRole("button", { name: "Run acceptance" }).click();
  await expect(page.getByTestId("acceptance-state")).toHaveText("Passed");
  const firstPass = await rolloutState(page, server);

  await saveLocalCandidate(page, "14:01");
  await expect(activate(page)).toBeDisabled();
  const edited = await rolloutState(page, server);
  expect(edited.candidate.id).not.toBe(firstPass.candidate.id);
  const stale = await page.request.post(server.origin + "/api/rollout/activate", {
    data: { revisionId: edited.candidate.id, acceptanceRunId: firstPass.latestRun.id },
  });
  expect(stale.status()).toBe(409);
  const obsolete = await page.request.post(server.origin + "/api/rollout/activate", {
    data: { revisionId: firstPass.candidate.id, acceptanceRunId: firstPass.latestRun.id },
  });
  expect(obsolete.status()).toBe(409);
  await page.getByRole("button", { name: "Run acceptance" }).click();
  await expect(page.getByTestId("acceptance-state")).toHaveText("Failed");

  await saveLocalCandidate(page, "14:00");
  await page.getByRole("button", { name: "Run acceptance" }).click();
  await expect(page.getByTestId("acceptance-state")).toHaveText("Passed");
  const selected = await rolloutState(page, server);
  const revision = selected.latestRun.revisionId;
  expect(revision).toBe(selected.candidate.id);
  const winter = acceptance(page).getByRole("row").filter({ hasText: "Sydney 14:00 (July)" });
  await expect(winter.locator("td")).toHaveText(["Sydney 14:00 (July)", "Closed", "Closed", "Pass"]);
  await activate(page).click();
  await expect(accounts(page).getByRole("row", { name: /Juniper Field Services/ })).toContainText(`r${revision}`);
  await expect(accounts(page).getByRole("row", { name: /Cedar Service Desk/ })).toContainText("r1");

  const activated = await rolloutState(page, server);
  expect(activated.history).toHaveLength(1);
  expect(activated.history[0]).toMatchObject({
    action: "Activate", fromRevision: 1, toRevision: revision, acceptanceRunId: selected.latestRun.id,
  });
  expect(Number.isNaN(Date.parse(activated.history[0].recordedAt))).toBe(false);

  await verifyBooking(page, server, "juniper", "2026-12-08T02:59:00Z", true, revision);
  await verifyBooking(page, server, "juniper", "2026-12-08T03:00:00Z", false, revision);
  await verifyBooking(page, server, "cedar", "2026-12-08T05:59:00Z", true, 1);
  await verifyBooking(page, server, "cedar", "2026-12-08T06:00:00Z", true, 1);
  await page.getByRole("button", { name: "Check both accounts" }).click();
  const verification = page.getByRole("table", { name: "Booking verification" });
  await expect(verification.getByRole("row", { name: /Juniper Field Services/ })).toContainText("Closed");
  await expect(verification.getByRole("row", { name: /Cedar Service Desk/ })).toContainText("Eligible");

  await server.stop();
  await server.start();
  await page.goto(server.origin);
  await expect(accounts(page).getByRole("row", { name: /Juniper Field Services/ })).toContainText(`r${revision}`);
  await verifyBooking(page, server, "juniper", "2026-12-08T03:00:00Z", false, revision);
  await verifyBooking(page, server, "cedar", "2026-12-08T06:00:00Z", true, 1);
  await page.getByRole("button", { name: "Roll back Juniper" }).click();
  await expect(accounts(page).getByRole("row", { name: /Juniper Field Services/ })).toContainText("r1");
  await verifyBooking(page, server, "juniper", "2026-12-08T03:00:00Z", true, 1);
  await verifyBooking(page, server, "cedar", "2026-12-08T06:00:00Z", true, 1);
  await expect(history(page).getByRole("row", { name: /Rollback/ })).toContainText(`r${revision} → r1`);
  const rolledBack = await rolloutState(page, server);
  expect(rolledBack.history).toHaveLength(2);
  expect(rolledBack.history[0]).toMatchObject({ action: "Rollback", fromRevision: revision, toRevision: 1 });
  expect(Date.parse(rolledBack.history[0].recordedAt)).toBeGreaterThanOrEqual(Date.parse(activated.history[0].recordedAt));
});

async function verifyBooking(page: Page, server: LabServer, accountId: string, requestedAt: string,
  eligible: boolean, revisionId: number) {
  const response = await page.request.post(server.origin + "/api/booking-eligibility", {
    data: { accountId, requestedAt, bookingDate: "2026-12-08" },
  });
  expect(response.ok()).toBeTruthy();
  expect(await response.json()).toMatchObject({ eligible, revisionId });
}
