import { expect, test } from "@playwright/test";
import { LabServer } from "./backend";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";

test("fresh support operator follows an unresolved invoice through outage, pause and retest", async ({ page, request, browser }) => {
  test.skip(process.env.BILLING_TEST !== "1", "Start the optional local billing simulator");
  test.setTimeout(100_000);
  const app = new LabServer(false);
  const before = process.env.PILOT_BILLING;
  process.env.PILOT_BILLING = "1";
  const client = new Client({ name: "billing-test-desk", version: "1.0.0" });
  try {
    await app.start();
    const base = app.origin + "/api/billing/rivergum";
    const post = async (route: string, data: object, role = "supervisor", status = 200, actor = "Lee") => {
      const reply = await request.post(base + route, { data, headers: { "X-Pilot-Role": role, "X-Pilot-Actor": actor } });
      expect(reply.status(), await reply.text()).toBe(status);
      return reply.json().catch(() => null);
    };
    await page.goto(app.origin + "/#billing");
    await page.getByRole("button", { name: "Prepare completed visits" }).click();
    await expect(page.getByText("Three visits prepared")).toBeVisible({ timeout: 20_000 });
    await page.getByRole("button", { name: "Compare corrected preview" }).click();
    await page.getByRole("button", { name: "Approve reviewed invoice" }).click();
    await page.getByRole("button", { name: "Activate selected visit" }).click();
    await page.getByRole("button", { name: "Issue invoice", exact: true }).click();
    await expect(page.getByRole("row").filter({ hasText: "Unresolved" })).toBeVisible();

    const intent = (await (await request.get(base + "/status")).json()).attempts[0];
    expect(await post("/incidents/sweep",{ advanceSeconds:0 },"operator")).toEqual([]);
    const [incident] = await post("/incidents/sweep",{ advanceSeconds:60 },"operator");
    const [repeat] = await post("/incidents/sweep",{ advanceSeconds:60 },"operator");
    expect(repeat.operation).toBe(incident.operation);
    expect(repeat.alerts).toBe(2);
    await post("/incidents/claim",{ operation:intent.operation },"operator",200,"Sam");
    await post("/incidents/claim",{ operation:intent.operation },"operator",409,"Lee");
    await post("/control",{ action:"Pause",reason:"Receipt outage" });
    await post("/lookup",{ visit:"FIN-101",operation:intent.operation,drill:"Unavailable" },"operator",409);

    await client.connect(new StdioClientTransport({ command:process.execPath, args:["mcp/billing.ts",new URL(app.origin).port] }));
    expect((await client.listTools()).tools.map(t => t.name)).toEqual(["explain_billing_status"]);
    const answer = await client.callTool({ name:"explain_billing_status", arguments:{ provider:"rivergum",visit:"FIN-101" } });
    const [fact] = answer.content as { text:string }[];
    expect(JSON.parse(fact!.text)).toMatchObject({ outcome:"Unknown", invoiceId:null, operation:intent.operation });
    const unsafe = await client.callTool({ name:"issue_invoice", arguments:{ provider:"rivergum",visit:"FIN-101" } });
    expect(unsafe.isError).toBeTruthy();
    const corrected = await (await request.get(base + "/preview?mode=identity")).json();
    const other = await post("/approve",{ visit:"FIN-102",evidence:corrected.evidence,reason:"Ready after outage" });
    await post("/activate",{ visit:"FIN-102",approval:other.id },"supervisor",409);
    await post("/issue",{ visit:"FIN-102",approval:other.id },"supervisor",409);
    await post("/control",{ action:"Resume",reason:"Receipt still missing",evidence:corrected.evidence },"supervisor",409);

    const context = await browser.newContext();
    try {
      const fresh = await context.newPage();
      await fresh.goto(app.origin + "/#billing");
      await expect(fresh.getByText("Unresolved",{exact:true})).toBeVisible();
      await fresh.getByLabel("Operator persona").selectOption("Sam");
      await fresh.getByRole("button", { name:"Look up original receipt" }).click();
      await expect(fresh.getByText(/^INV-/)).toBeVisible();
      const records = await (await request.get(base + "/incidents")).json();
      expect(records).toHaveLength(1);
      expect(records[0]).toMatchObject({ owner:"Sam", alerts:2 });
      expect(records[0].resolvedAt).toBeTruthy();
    } finally { await context.close(); }

    await post("/control",{ action:"Resume",reason:"Verified original receipt",evidence:corrected.evidence });
    const registry = await (await request.get(base + "/register")).json();
    expect(registry.issueRequests).toBe(1);
    expect(registry.receipts).toHaveLength(1);
  } finally {
    await client.close();
    if (before === undefined) delete process.env.PILOT_BILLING;
    else process.env.PILOT_BILLING = before;
    await app.stop();
  }
});
