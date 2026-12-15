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
    await page.getByRole("button", { name: "Compare faulty preview" }).click();
    await expect(page.getByText("Matching totals")).toBeVisible();
    await expect(page.getByRole("row").filter({ hasText: "FIN-101" })).toContainText("Payer, currency or amount differs");
    await expect(page.getByRole("row").filter({ hasText: "FIN-102" })).toContainText("Payer, currency or amount differs");
    await page.getByRole("button", { name: "Compare corrected preview" }).click();
    await expect(page.getByText("Eligible for review")).toBeVisible();
    const ledger = await request.get(app.origin + "/api/billing/rivergum/register");
    expect(ledger.ok()).toBeTruthy();
    expect(await ledger.json()).toEqual({ receipts: [], issueRequests: 0 });
  } finally {
    if (original === undefined) delete process.env.PILOT_BILLING;
    else process.env.PILOT_BILLING = original;
    await app.stop();
  }
});
