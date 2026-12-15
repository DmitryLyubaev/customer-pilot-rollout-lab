import { readFile } from "node:fs/promises";
import { expect, test } from "@playwright/test";
import { LabServer } from "./backend";

test("billing shadow comparison finds the two faults behind A$200 and issues nothing", async ({ page, request }) => {
  test.skip(process.env.BILLING_TEST !== "1", "Start the optional local billing simulator");
  const app = new LabServer(false);
  const original = process.env.PILOT_BILLING;
  process.env.PILOT_BILLING = "1";
  try {
    await app.start();
    await page.goto(app.origin + "/#billing");
    await page.getByRole("button", { name: "Prepare completed visits" }).click();
    await expect(page.getByText("Three visits prepared")).toBeVisible({ timeout: 20_000 });
    const downloadLink = page.getByRole("link", { name: /Download .* evidence/ });
    async function compareAndDownload(mode: string, button: string, held: string[]) {
      const preview = page.waitForResponse(response =>
        response.url().endsWith("/preview?mode=" + mode) && response.ok());
      await page.getByRole("button", { name: button }).click();
      const report = await (await preview).json();
      await expect(page.getByText(held.length ? "Hold release" : "Eligible for review", { exact: true })).toBeVisible();
      await expect(page.getByText("Matching totals")).toBeVisible();
      const download = page.waitForEvent("download");
      await downloadLink.click();
      const snapshot = JSON.parse(await readFile(await (await download).path(), "utf8"));
      expect(snapshot).toEqual({ ...report, provider: "rivergum", mode });
      expect(snapshot.rows.filter((row: { hold: boolean }) => row.hold)
        .map((row: { visit: string }) => row.visit)).toEqual(held);
    }
    await compareAndDownload("positional", "Compare faulty preview", ["FIN-101", "FIN-102"]);
    await expect(page.getByRole("row").filter({ hasText: "FIN-101" })).toContainText("Payer, currency or amount differs");
    await expect(page.getByRole("row").filter({ hasText: "FIN-102" })).toContainText("Payer, currency or amount differs");
    await compareAndDownload("warranty", "Check warranty UAT", ["FIN-103"]);
    await compareAndDownload("identity", "Compare corrected preview", []);
    await page.getByLabel("Billing provider").selectOption("wattle");
    await expect(downloadLink).toHaveCount(0);
    const ledger = await request.get(app.origin + "/api/billing/rivergum/register");
    expect(ledger.ok()).toBeTruthy();
    expect(await ledger.json()).toEqual({ receipts: [], issueRequests: 0 });
  } finally {
    if (original === undefined) delete process.env.PILOT_BILLING;
    else process.env.PILOT_BILLING = original;
    await app.stop();
  }
});
