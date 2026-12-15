import { mkdir, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { expect, test } from "@playwright/test";
import { LabServer } from "./backend";
import { billingCheckpoint } from "./billing-aspire";

test("five-minute finance walkthrough ends with two original invoices and a safe stop", async ({ page, request }) => {
  test.skip(process.env.BILLING_TEST !== "1", "Start the optional local billing simulator");
  test.setTimeout(120_000);
  const app = new LabServer(false);
  const previous = process.env.PILOT_BILLING;
  process.env.PILOT_BILLING = "1";
  const folder = process.env.BILLING_EVIDENCE_DIR;
  const telemetry = process.env.BILLING_VERIFY_ASPIRE === "1";
  const btn = (name: string) => page.getByRole("button",{ name, exact:true });
  const fetchEvidence = async (path: string) => {
    const response = await request.get(app.origin + "/api/billing/rivergum/" + path);
    expect(response.ok(),await response.text()).toBeTruthy();
    return response.json();
  };
  const save = async (name: string, content: object) => {
    if (folder) await writeFile(join(folder,name),JSON.stringify(content,null,2) + "\n");
  };
  try {
    if (folder) await mkdir(folder,{ recursive:true });
    await app.start();
    await page.goto(app.origin + "/#billing");
    await btn("Prepare completed visits").click();
    await expect(page.getByText("Three visits prepared")).toBeVisible({ timeout: 20_000 });

    await btn("Compare faulty preview").click();
    await expect(page.getByText("Hold release",{exact:true})).toBeVisible();
    const before = await fetchEvidence("preview?mode=positional");
    expect(before.rows.filter((row: { hold: boolean }) => row.hold)).toHaveLength(2);
    expect(before.expectedCents).toBe(20000);
    expect(before.observedCents).toBe(20000);
    expect((await fetchEvidence("register")).receipts).toEqual([]);
    await save("before.json",before);
    if (folder) await page.locator(".billing-panel").first().screenshot({ path:join(folder,"before.png") });
    await btn("Check warranty UAT").click();
    await expect(page.getByText("Warranty invoice forbidden, including A$0")).toBeVisible();
    await btn("Compare corrected preview").click();
    await expect(page.getByText("Eligible for review")).toBeVisible();

    await btn("Approve reviewed invoice").click();
    await btn("Activate selected visit").click();
    await btn("Issue invoice").click();
    await expect(page.getByText("Unresolved",{ exact:true })).toBeVisible();
    const unresolved = await fetchEvidence("readiness");
    expect(unresolved.decision).toBe("HOLD");
    expect(unresolved.register.issueRequests).toBe(1);
    const original = unresolved.register.receipts[0];
    await save("receipt-unresolved.json",unresolved);
    if (telemetry) await billingCheckpoint(original.operation,"issued");

    await app.stop();
    await app.start();
    await page.goto(app.origin + "/#billing");
    await btn("Look up original receipt").click();
    await expect(page.getByText(original.invoiceId,{ exact:true })).toBeVisible();
    if (telemetry) {
      const proof = await billingCheckpoint(original.operation,"recovered");
      if (proof) await save("aspire.json",proof);
    }
    await btn("Compare corrected preview").click();
    await page.getByLabel("Billable visit").selectOption("FIN-102");
    await page.getByLabel("Lose reply after commit").uncheck();
    await btn("Approve reviewed invoice").click();
    await btn("Activate selected visit").click();
    await btn("Issue invoice").click();
    await expect(page.getByRole("row").filter({hasText:"FIN-102"}).filter({hasText:/INV-/})).toBeVisible();

    await btn("Reconcile invoice register").click();
    await expect(page.getByText("GO",{exact:true})).toBeVisible();
    const recovered = await fetchEvidence("readiness");
    expect(recovered).toMatchObject({ decision:"GO",visits:3,invoices:2,netCents:20000,warrantyExcluded:1,openDiscrepancies:0,duplicateReceipts:0 });
    expect(recovered.register.receipts[0]).toEqual(original);
    expect(recovered.register.issueRequests).toBe(2);
    await save("after.json",recovered);
    if (folder) await page.getByRole("heading",{name:"Supervisor go/no-go"}).locator("..").screenshot({ path:join(folder,"after.png") });

    await btn("Record customer retest").click();
    await expect(page.getByText("Customer retest recorded")).toBeVisible();
    await btn("Disable new billing").click();
    await expect(page.getByText("New invoice issues paused")).toBeVisible();
    await btn("Reconcile invoice register").click();
    await expect(page.getByText("New invoice issues are paused",{exact:true})).toBeVisible();
    const disabled = await fetchEvidence("readiness");
    expect(disabled.decision).toBe("HOLD");
    expect(disabled.register).toEqual(recovered.register);
    expect(disabled.history.at(-1).action).toBe("Disable");
    await save("disabled.json",disabled);
  } finally {
    await app.stop();
    if (previous === undefined) delete process.env.PILOT_BILLING;
    else process.env.PILOT_BILLING = previous;
  }
});
