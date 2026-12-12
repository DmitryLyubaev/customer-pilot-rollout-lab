import { test, expect } from "@playwright/test";
import { readFile } from "node:fs/promises";
import { LabServer } from "./backend.js";

test("Rivergum customer walkthrough from broken CSV to two exported North reports", async ({ page }) => {
  test.setTimeout(90000);
  const server = new LabServer();
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  const visit = (name: string) => page.getByRole("table", { name: "Customer bookings" }).getByRole("row", { name });
  async function book(reference: string, status: string, dispatchText: string) {
    const row = visit(reference);
    await row.getByRole("button", { name: "Confirm visit" }).click();
    // Wait for the worker independently of the screen's automatic post-confirmation refresh.
    await expect.poll(async () => {
      const response = await page.request.get(server.origin + "/api/rivergum/bookings");
      expect(response.ok()).toBeTruthy();
      const rows: { reference: string; state: string }[] = await response.json();
      return rows.find(item => item.reference === reference)?.state;
    }, { timeout: 10_000, message: reference + " dispatch state" }).toBe(status);
    await button("Refresh bookings").click();
    await expect(row.getByRole("cell", { name: "Confirmed", exact: true })).toBeVisible();
    await expect(row).toContainText(dispatchText);
  }
  async function exportReport(phase: string, matches: number) {
    const result = page.waitForResponse(res => res.url().endsWith("/report"));
    await button("Reconcile North").click();
    const report = await (await result).json();
    expect(report).toMatchObject({ matched: matches, expected: 3, conflicts: 3 - matches,
      eligible: matches === 3, distinctJobs: 3, duplicates: 0, exceptions: 3 - matches, southActive: false });
    await expect(page.getByText(matches + " of 3 North bookings matched", { exact: false })).toBeVisible();
    const table = page.getByRole("table", { name: "North reconciliation" });
    const download = page.waitForEvent("download");
    await page.getByRole("link", { name: "Download CSV" }).click();
    const file = await download;
    const lines = (await readFile(await file.path(), "utf8")).trim().split(/\r?\n/);
    expect(lines).toHaveLength(4);
    for (const [index, row] of (await table.getByRole("row").all()).entries()) {
      const cells = await row.locator("th,td").allTextContents();
      expect(lines[index]).toBe(cells.map(value => '"' + value.replaceAll('"', '""') + '"').join(","));
    }
    if (process.env.PILOT_EXPORT_DIR) await file.saveAs(process.env.PILOT_EXPORT_DIR + "/" + phase + ".csv");
  }
  await server.start();
  try {
    await page.goto(server.origin + "/#dispatch");
    await button("Preview CSV").click();
    await expect(page.getByRole("alert")).toContainText("duplicate");
    for (const file of ["Sydney mapping", "Brisbane mapping"]) {
      await button(file).click();
      await button("Preview CSV").click();
      await button("Save draft").click();
      await button("Run preflight").click();
      await button("Compare examples").click();
      const examples = page.getByRole("table", { name: "Visit examples" });
      await expect(examples).toContainText(file.startsWith("Sydney") ? "14:00" : "13:00");
    }
    await page.getByLabel("Decision reason").fill("North route and visit times verified");
    await button("Approve North").click();
    await button("Activate North").click();
    await expect(button("Pause North")).toBeVisible();
    await book("RG-N-101", "Linked", "Job 1");
    await visit("RG-N-101").getByRole("button", { name: "Redeliver callback" }).click();
    await book("RG-S-201", "Manual", "Manual");
    await book("RG-N-102", "Checking", "Booking confirmed - checking dispatch");
    await expect.poll(async () => (await (await page.request.get(server.origin + "/api/rivergum/counts")).json()).jobs).toBe(2);
    await button("Advance 299s").click();
    await expect(page.getByText(/299s elapsed/)).toBeVisible();
    await button("Advance 1s").click();
    await expect(page.getByText(/1 open/)).toBeVisible();
    await server.stop();
    await server.start();
    await page.goto(server.origin + "/#dispatch");
    await button("Look up job").click();
    await expect(visit("RG-N-102")).toContainText("Job 2");
    await book("RG-N-103", "Conflict", "Contact support");
    await exportReport("before", 2);
    await button("Refresh evidence").click();
    await button("Partner corrects route").click();
    await expect(page.getByText(/dispatcher corrected/)).toBeVisible();
    await button("Refresh evidence").click();
    await page.getByLabel("Resolution reason").fill("Verified North route");
    await button("Link matching job").click();
    await expect(visit("RG-N-103")).toContainText("Job 3");
    await exportReport("after", 3);
    await expect(page.getByRole("table", { name: "North reconciliation" })).toContainText("Recovered by lookup");
    await expect(visit("RG-S-201")).toContainText("Manual");
    expect(await (await page.request.get(server.origin + "/api/rivergum/counts")).json()).toEqual({ creates: 3, lookups: 1, jobs: 3 });
  } finally {
    await server.stop();
  }
});
