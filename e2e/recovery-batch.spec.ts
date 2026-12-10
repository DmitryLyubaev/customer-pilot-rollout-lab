import { test, expect, type Locator, type Page } from "@playwright/test";
import { LabServer } from "./backend.js";
import { enableRecovery } from "./recovery-test-support.js";

const batchTest = test.extend<{ server: LabServer }>({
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

const batchesPath = "/api/recovery/juniper/batches";

batchTest("the saved Juniper batch resumes only queued work after server restart", async ({ page, server }) => {
  const cedarPath = "/api/support/cedar/CED-204";
  const cedarBefore = await read(page, server, cedarPath);
  const rolloutBefore = await read(page, server, "/api/rollout");
  await page.goto(`${server.origin}/#recovery`);
  await page.getByRole("button", { name: "Compare bookings" }).click();
  const comparison = page.getByRole("table", { name: "Booking comparison" });
  await expect(row(comparison, "JUN-201")).toContainText("Missing callback");
  await page.getByRole("button", { name: "Review batch" }).click({ timeout: 4_000 });

  const review = page.getByRole("table", { name: "Batch review" });
  await expect(row(review, "JUN-301")).toContainText("Missing callback");
  await expect(row(review, "JUN-302")).toContainText("Missing callback");
  await expect(row(review, "JUN-303")).toContainText("Already confirmed");
  await expect(row(review, "JUN-304")).toContainText("Conflict");
  const submitted = page.waitForResponse(response => new URL(response.url()).pathname === batchesPath
    && response.request().method() === "POST");
  await page.getByRole("button", { name: "Approve batch and pause after first" }).click();
  const create = await submitted;
  expect(create.ok()).toBeTruthy();
  const batch = await create.json();

  const panel = page.getByRole("region", { name: "Recovery batch" });
  const items = panel.getByRole("table", { name: "Batch items" });
  const refresh = panel.getByRole("button", { name: "Refresh batch" });
  await refreshUntil(page, refresh, batch.id, "Interrupted");
  await expect(panel.getByText("Interrupted", { exact: true })).toBeVisible();
  await expect(row(items, "JUN-301")).toContainText("Applied");
  await expect(row(items, "JUN-302")).toContainText("Queued");
  await expect(row(items, "JUN-303")).toContainText("Duplicate");
  await expect(row(items, "JUN-304")).toContainText("Conflict");
  expect(await read(page, server, "/api/support/juniper/JUN-302")).toMatchObject({
    booking: { status: "Pending" }, confirmationCount: 0,
  });

  await server.stop();
  await server.start();
  await page.goto(`${server.origin}/#recovery`);
  const loaded = page.waitForResponse(response => new URL(response.url()).pathname === `${batchesPath}/latest`);
  await panel.getByRole("button", { name: "Load last batch" }).click();
  const latest = await loaded;
  expect(latest.ok()).toBeTruthy();
  expect((await latest.json()).id).toBe(batch.id);

  const resumed = await refreshUntil(page, refresh, batch.id, "NeedsInvestigation");
  await expect(panel.getByText("Needs investigation", { exact: true })).toBeVisible();
  await expect(panel).toContainText(batch.id);
  await expect(row(items, "JUN-301")).toContainText("Applied");
  await expect(row(items, "JUN-301")).not.toContainText("Resumed");
  await expect(row(items, "JUN-302")).toContainText("Applied");
  await expect(row(items, "JUN-302")).toContainText("Resumed");
  await expect(row(items, "JUN-303")).toContainText("Duplicate");
  await expect(row(items, "JUN-304")).toContainText("Conflict");
  const repaired = resumed.items.find((item: { reference: string }) => item.reference === "JUN-302");
  expect(repaired).toMatchObject({
    outcome: "Applied", resumed: true, eventId: expect.any(String), attemptId: expect.any(Number), traceId: expect.stringMatching(/^[a-f0-9]{32}$/),
  });
  await expect(row(items, "JUN-302")).toContainText(repaired.traceId);

  for (const [reference, confirmationCount] of [["JUN-301", 1], ["JUN-302", 1], ["JUN-303", 1], ["JUN-304", 0]] as const) {
    expect(await read(page, server, `/api/support/juniper/${reference}`)).toMatchObject({ confirmationCount });
  }
  await page.getByRole("link", { name: "Support timeline" }).click();
  await page.getByLabel("Booking reference").fill("JUN-302");
  await page.getByRole("button", { name: "Search timeline" }).click();
  const recoveredEvent = page.getByRole("region", { name: "Timeline for JUN-302" }).getByRole("article");
  await expect(recoveredEvent).toContainText(repaired.eventId);
  await expect(recoveredEvent.getByRole("row", { name: /Recovery/ })).toContainText("Applied");
  expect(await read(page, server, cedarPath)).toEqual(cedarBefore);
  expect(await read(page, server, "/api/rollout")).toEqual(rolloutBefore);
});

function row(table: Locator, reference: string) {
  return table.getByRole("row").filter({ has: table.page().getByRole("rowheader", { name: reference, exact: true }) });
}

async function refreshUntil(page: Page, refresh: Locator, id: string, status: string) {
  let current;
  await expect.poll(async () => {
    const refreshed = page.waitForResponse(response => new URL(response.url()).pathname === `${batchesPath}/${id}`);
    await refresh.click();
    const response = await refreshed;
    expect(response.ok()).toBeTruthy();
    current = await response.json();
    return current.status;
  }).toBe(status);
  return current!;
}

async function read(page: Page, server: LabServer, path: string) {
  const response = await page.request.get(server.origin + path);
  expect(response.ok(), path).toBeTruthy();
  return await response.json();
}
