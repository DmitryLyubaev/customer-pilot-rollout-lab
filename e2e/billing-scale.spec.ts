import { expect, test } from "@playwright/test";
import { LabServer } from "./backend";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";

test.describe("billing provider onboarding and comparison", () => {
  let app: LabServer;
  let previous: string | undefined;
  test.beforeEach(async () => {
    test.skip(process.env.BILLING_TEST !== "1", "Start the optional local billing simulator");
    previous = process.env.PILOT_BILLING;
    process.env.PILOT_BILLING = "1";
    app = new LabServer(false);
    await app.start();
  });
  test.afterEach(async () => {
    if (!app) return;
    await app.stop();
    if (previous === undefined) delete process.env.PILOT_BILLING;
    else process.env.PILOT_BILLING = previous;
  });

  test("overlapping visit identities keep portal, partner, export and MCP evidence separate", async ({ page, request }) => {
    test.setTimeout(90_000);
    const post = async (provider: string, path: string, data: object, expected = 200, role = "supervisor") => {
      const r = await request.post(app.origin + "/api/billing/" + provider + path,
        { data, headers: { "X-Pilot-Role": role } });
      expect(r.status(),await r.text()).toBe(expected);
      return r.json();
    };
    const get = async (provider: string, path: string) => {
      const r = await request.get(app.origin + "/api/billing/" + provider + path);
      expect(r.ok(),await r.text()).toBeTruthy();
      return r.json();
    };
    const orders = [];
    for (const provider of ["rivergum","wattle"]) {
      await post(provider,"/prepare",{});
      const report = await get(provider,"/preview?mode=identity");
      const approval = await post(provider,"/approve",{ visit:"FIN-101",evidence:report.evidence,reason:"Checked exact source record" });
      const pick = { visit:"FIN-101",approval:approval.id };
      await post(provider,"/activate",pick);
      orders.push(await post(provider,"/issue",pick));
    }
    const [rg,wt] = orders;
    expect(rg.receipt.invoiceId).not.toBe(wt.receipt.invoiceId);
    expect(rg.order.line).toMatchObject({ visit:"FIN-101",payer:"A",cents:12000 });
    expect(wt.order.line).toMatchObject({ visit:"FIN-101",payer:"WT-A",cents:9500 });
    await post("wattle","/lookup",{ visit:"FIN-101",operation:rg.operation },409,"operator");
    for (const [provider, attempt] of [["rivergum",rg],["wattle",wt]] as const) {
      const exported = await get(provider,"/export");
      expect(exported.provider).toBe(provider);
      expect(exported.receipts.map((receipt: { invoiceId:string }) => receipt.invoiceId)).toEqual([attempt.receipt.invoiceId]);
    }

    const client = new Client({ name: "scope-check", version: "1.0.0" });
    try {
      await client.connect(new StdioClientTransport({ command:process.execPath,args:["mcp/billing.ts",new URL(app.origin).port] }));
      const result = await client.callTool({ name:"explain_billing_status", arguments:{provider:"wattle",visit:"FIN-101"} });
      const [fact] = result.content as { text:string }[];
      expect(JSON.parse(fact!.text)).toMatchObject({ provider:"wattle",invoiceId:wt.receipt.invoiceId });
    } finally { await client.close(); }

    await page.goto(app.origin + "/#billing");
    await page.getByLabel("Billing provider").selectOption("wattle");
    await page.getByRole("button",{name:"Compare corrected preview"}).click();
    await expect(page.getByRole("row").filter({hasText:"WT-A"})).toContainText("A$95.00");
    const rgReport = await get("rivergum","/preview?mode=identity");
    const beforeAmend = await post("rivergum","/approve",{ visit:"FIN-102",evidence:rgReport.evidence,reason:"Original payer checked" });
    await post("rivergum","/amend",{visit:"FIN-102",payer:"Replacement"});
    await post("rivergum","/activate",{visit:"FIN-102",approval:beforeAmend.id},409);
  });

  test("operator resumes the same 10000-visit checkpoint after a process restart", async ({ page }) => {
    test.setTimeout(80_000);
    await page.goto(app.origin + "/#billing");
    await page.getByRole("button",{name:"Start 10,000-visit comparison"}).click();
    await page.getByRole("button",{name:"Compare next page"}).click();
    await expect(page.getByText("250 / 10000 checked")).toBeVisible();
    await app.stop();
    await app.start();
    await page.goto(app.origin + "/#billing");
    await expect(page.getByText("250 / 10000 checked")).toBeVisible();
    await page.getByRole("button",{name:"Compare remaining pages"}).click();
    await expect(page.getByText("10000 / 10000 checked")).toBeVisible({ timeout: 30000 });
    await expect(page.getByText("50 discrepancies · HOLD")).toBeVisible();
  });
});
