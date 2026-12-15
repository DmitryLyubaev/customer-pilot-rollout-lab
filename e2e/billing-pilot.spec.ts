import { expect, test, type APIRequestContext } from "@playwright/test";
import { LabServer } from "./backend";
import { billingCheckpoint } from "./billing-aspire";

function desk(request: APIRequestContext, app: LabServer) {
  const path = (route: string) => app.origin + "/api/billing/" + route;
  return {
    read: async (route: string) => {
      const reply = await request.get(path(route));
      expect(reply.ok(), await reply.text()).toBeTruthy();
      return reply.json();
    },
    send: async (route: string, data: object = {}, role = "supervisor", code = 200) => {
      const reply = await request.post(path(route), { data, headers: { "X-Pilot-Role": role, "X-Pilot-Actor": "Lee" } });
      expect(reply.status(), await reply.text()).toBe(code);
      return reply.json().catch(() => null);
    },
  };
}

test("billing pilot recovers a committed invoice across restart and releases the second once", async ({ request }) => {
  test.skip(process.env.BILLING_TEST !== "1", "Start the optional local billing simulator");
  test.setTimeout(90_000);
  const app = new LabServer(false);
  const original = process.env.PILOT_BILLING;
  process.env.PILOT_BILLING = "1";
  try {
    await app.start();
    const api = desk(request, app);
    await api.send("prepare");
    const preview = await api.read("rivergum/preview?mode=identity");
    const pick = { visit: "FIN-101", evidence: preview.evidence, reason: "Checked approved payer and amount" };
    await api.send("rivergum/approve", pick, "operator", 403);
    await api.send("rivergum/approve", { ...pick, visit: "FIN-103" }, "supervisor", 409);
    await api.send("rivergum/approve", { ...pick, evidence: "old" }, "supervisor", 409);
    const first = await api.send("rivergum/approve", pick);
    const selection = { visit: pick.visit, approval: first.id };
    await api.send("rivergum/issue", selection, "supervisor", 409);
    await api.send("rivergum/activate", selection);
    await api.send("rivergum/issue", { ...selection, visit: "FIN-102" }, "supervisor", 409);
    const [a,b] = await Promise.all([
      api.send("rivergum/issue", { ...selection, loseReply: true }),
      api.send("rivergum/issue", { ...selection, loseReply: true }),
    ]);
    expect(a.operation).toBe(b.operation);
    const ledger = await api.read("rivergum/register");
    expect(ledger.issueRequests).toBe(1);
    expect(ledger.receipts).toHaveLength(1);

    if (process.env.BILLING_VERIFY_ASPIRE === "1") await billingCheckpoint(a.operation,"issued");
    await app.stop();
    await app.start();
    if (process.env.BILLING_VERIFY_ASPIRE !== "1")
      await api.send("rivergum/lookup", { visit: pick.visit, operation: a.operation, drill: "Mismatch" }, "operator", 409);
    let state = await api.read("rivergum/status");
    expect(state.attempts[0].state).toBe("Unresolved");
    const receipt = await api.send("rivergum/lookup", { visit: pick.visit, operation: a.operation }, "operator");
    expect(receipt.invoiceId).toBe(ledger.receipts[0].invoiceId);
    if (process.env.BILLING_VERIFY_ASPIRE === "1") await billingCheckpoint(a.operation,"recovered");
    const next = await api.read("rivergum/preview?mode=identity");
    const second = await api.send("rivergum/approve", { ...pick, visit: "FIN-102", evidence: next.evidence });
    const chosen = { visit: "FIN-102", approval: second.id };
    await api.send("rivergum/activate", chosen);
    await api.send("rivergum/issue", chosen);
    const final = await api.read("rivergum/register");
    expect(final.issueRequests).toBe(2);
    expect(final.receipts.map((r: { line: { visit: string; payer: string; cents: number } }) =>
      [r.line.visit, r.line.payer, r.line.cents])).toEqual([["FIN-101","A",12000],["FIN-102","B",8000]]);
    state = await api.read("rivergum/status");
    expect(state.attempts.map((a: { state: string }) => a.state)).toEqual(["Verified","Verified"]);
  } finally {
    if (original === undefined) delete process.env.PILOT_BILLING;
    else process.env.PILOT_BILLING = original;
    await app.stop();
  }
});
