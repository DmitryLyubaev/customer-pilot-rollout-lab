import { useState } from "react";
import { request, errorMessage } from "./shared";
import type { Receipt } from "./billing-release";

type Decision = { evidence: string; decision: string; visits: number; invoices: number; warrantyExcluded: number; netCents: number;
  duplicateReceipts: number; openDiscrepancies: number; reasons: string[]; register?: { receipts: Receipt[] } };

export function BillingDecision({ provider }: { provider: string }) {
  const base = "/api/billing/" + provider;
  const [result,setResult] = useState<Decision>();
  const [busy,setBusy] = useState(false);
  const [error,setError] = useState("");
  const [recorded,setRecorded] = useState(false);

  async function record() {
    if (!result) return;
    setBusy(true);
    setError("");
    try {
      await request(base + "/retest",{ evidence: result.evidence,reason: "Customer checked both simulated invoice IDs, payers and amounts" },
        { "X-Pilot-Role": "supervisor" });
      setRecorded(true);
    } catch (e) { setError(errorMessage(e)); }
    finally { setBusy(false); }
  }

  async function check() {
    setBusy(true);
    setResult(undefined);
    setRecorded(false);
    setError("");
    try { setResult(await request<Decision>(base + "/readiness")); }
    catch (e) { setError(errorMessage(e)); }
    finally { setBusy(false); }
  }

  return <section className="billing-panel">
    <h2>Supervisor go/no-go</h2>
    <button disabled={busy} onClick={() => void check()}>Reconcile invoice register</button>
    {error && <p role="alert">{error}</p>}
    {result && <>
      <p><strong className={result.decision === "GO" ? "billing-clear" : "billing-held"}>{result.decision}</strong>{" · "}
        {result.visits} visits, {result.invoices} invoices, {result.warrantyExcluded} warranty excluded</p>
      <p>A${(result.netCents / 100).toFixed(2)} · {result.duplicateReceipts} duplicates · {result.openDiscrepancies} open discrepancies</p>
      {result.decision === "GO" && <button disabled={busy || recorded} onClick={() => void record()}>Record customer retest</button>}
      {recorded && <p role="status">Customer retest recorded</p>}
      {result.reasons.length > 0 && <ul>{result.reasons.map((reason,index) => <li key={index}>{reason}</li>)}</ul>}
      {result.register && <div className="billing-table"><table>
        <thead><tr><th>Visit</th><th>Payer</th><th>Invoice reference</th><th>Amount</th></tr></thead>
        <tbody>{result.register.receipts.map(row => <tr key={row.invoiceId}>
          <th scope="row">{row.line.visit}</th><td>{row.line.payer}</td><td>{row.invoiceId}</td>
          <td>A${(row.line.cents / 100).toFixed(2)}</td>
        </tr>)}</tbody>
      </table></div>}
    </>}
  </section>;
}
