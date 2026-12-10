import { test, expect, type Page } from "@playwright/test";
import { LabServer } from "./backend.js";

const comparisonTest = test.extend<{ server: LabServer }>({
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

comparisonTest("manual Juniper comparison shows the missing callback without changing booking, support, or rollout state", async ({ page, server }) => {
  const comparisonPath = "/api/recovery/juniper/comparison";
  const methods: string[] = [];
  page.on("request", request => {
    if (new URL(request.url()).pathname === comparisonPath) methods.push(request.method());
  });

  await page.goto(server.origin);
  await page.getByRole("link", { name: "Callback recovery" }).click({ timeout: 4_000 });
  await expect(page).toHaveURL(/#recovery$/);
  const compare = page.getByRole("button", { name: "Compare bookings" });
  await expect(compare).toBeEnabled();
  const table = page.getByRole("table", { name: "Booking comparison" });
  await expect(table).toHaveCount(0);

  const before = await recoveryState(page, server);
  expect(before[0]).toMatchObject({ status: "Pending", confirmedAt: null });
  expect(before[1]).toMatchObject({ confirmationCount: 0, events: [] });
  expect(before[2]).toMatchObject({ status: "Confirmed" });
  expect(methods).toEqual([]);

  const responsePromise = page.waitForResponse(response => new URL(response.url()).pathname === comparisonPath);
  await compare.click();
  const response = await responsePromise;
  expect(response.ok()).toBeTruthy();
  const comparison = await response.json();
  expect(comparison.accountId).toBe("juniper");
  const row = table.getByRole("row", { name: /JUN-201/ });
  await expect(row).toContainText("Missing callback");
  await expect(row).toContainText("Pending");
  await expect(row).toContainText("Confirmed");
  await expect(row).toContainText("PARTNER-JUN-201");
  await expect(row).toContainText("0 callbacks");
  await expect(row).toContainText("0 confirmations");
  const partnerSnapshot = comparison.rows.find((item: { reference: string }) => item.reference === "JUN-201");
  await expect(row).toContainText(`Snapshot v${partnerSnapshot.snapshotVersion}`);
  await expect(row.locator("time")).toHaveAttribute("datetime", partnerSnapshot.observedAt);
  await expect(table.getByRole("row", { name: /CED-/ })).toHaveCount(0);
  expect(methods).toEqual(["GET"]);

  const cedar = await page.request.get(server.origin + "/api/recovery/cedar/comparison");
  expect(cedar.status()).toBe(404);
  expect(await recoveryState(page, server)).toEqual(before);
});

async function recoveryState(page: Page, server: LabServer) {
  return await Promise.all([
    "/api/bookings/juniper/JUN-201",
    "/api/support/juniper/JUN-201",
    "/api/bookings/cedar/CED-204",
    "/api/support/cedar/CED-204",
    "/api/rollout",
  ].map(async path => {
    const response = await page.request.get(server.origin + path);
    expect(response.ok(), path).toBeTruthy();
    return await response.json();
  }));
}
