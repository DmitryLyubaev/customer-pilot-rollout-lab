import { useEffect, useState } from "react";
import { errorMessage, request } from "./shared";
import { BillingDecision } from "./billing-decision";
import { BillingBatch } from "./billing-batch";
import { BillingRelease } from "./billing-release";
import "./billing.css";

type Line = { payer: string; currency: string; cents: number; warranty?: boolean };
type Row = { provider: string; visit: string; expected?: Line; observed: Line[]; completion?: { reason: string }; hold: boolean; reason: string };
type Report = { evidence: string; expectedCents: number; observedCents: number; rows: Row[]; totalsMatch: boolean; clear: boolean };
type ComparisonMode = "positional" | "identity" | "warranty";
type ComparisonSnapshot = Report & { provider: string; mode: ComparisonMode };
const money = (cents?: number) => cents === undefined ? "Missing" : "A$" + (cents / 100).toFixed(2);
const base = "/api/billing";

export function BillingView() {
  const [enabled, setEnabled] = useState<boolean>();
  const [report, setReport] = useState<ComparisonSnapshot>();
  const [provider, setProvider] = useState("rivergum");
  const [deskRevision,setDeskRevision] = useState(0);
  const invalidateDecision = () => setDeskRevision(revision => revision + 1);
  const scoped = base + "/" + provider;
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => { void request<{ enabled: boolean }>(base).then(r => setEnabled(r.enabled)).catch(() => setEnabled(false)); }, []);

  async function run(action: () => Promise<void>) {
    setBusy(true);
    setError("");
    try { await action(); }
    catch (e) { setError(errorMessage(e)); }
    finally { setBusy(false); }
  }

  async function compare(mode: ComparisonMode) {
    setReport(undefined);
    invalidateDecision();
    const comparison = await request<Report>(scoped + "/preview?mode=" + mode);
    setReport({ ...comparison, provider, mode });
  }

  if (enabled !== true) return <main className="workspace billing"><p>{enabled === false ?
    "Start the finance rehearsal with npm run billing." : "Checking billing availability."}</p></main>;
  return <main className="workspace billing">
    <section className="billing-panel">
      <label>Billing provider <select value={provider} disabled={busy} onChange={e => {
        setProvider(e.target.value);
        setReport(undefined);
        setMessage("");
        setError("");
      }}><option value="rivergum">Rivergum</option><option value="wattle">Wattle</option></select></label>
      <div className="billing-title"><div><h2>Can we release these invoices?</h2>
        <p>Compare the approved work orders with the billing preview by visit and payer.</p></div>
        <button disabled={busy} onClick={() => void run(async () => {
          setReport(undefined);
          await request(scoped + "/prepare", {});
          setMessage("Three visits prepared");
        })}>Prepare completed visits</button></div>
      <div className="billing-actions">
        <button disabled={busy} onClick={() => void run(() => compare("positional"))}>Compare faulty preview</button>
        <button disabled={busy} onClick={() => void run(() => compare("identity"))}>Compare corrected preview</button>
        <button disabled={busy} onClick={() => void run(() => compare("warranty"))}>Check warranty UAT</button>
      </div>
      {message && <p role="status">{message}</p>}
      {error && <p role="alert">{error}</p>}
      {report && <>
        <p><a href={"data:application/json;charset=utf-8," + encodeURIComponent(JSON.stringify(report, null, 2) + "\n")}
          download={report.provider + "-" + report.mode + "-comparison.json"}>Download comparison evidence</a></p>
        <div className="billing-totals">
          <div><span>Approved work orders</span><strong>{money(report.expectedCents)}</strong></div>
          <div><span>Partner preview</span><strong>{money(report.observedCents)}</strong></div>
          <div><span>{report.totalsMatch ? "Matching totals" : "Totals differ"}</span>
            <strong className={report.clear ? "billing-clear" : "billing-held"}>{report.clear ? "Eligible for review" : "Hold release"}</strong></div>
        </div>
        <div className="billing-table"><table>
          <thead><tr><th>Visit</th><th>Expected payer and amount</th><th>Preview payer and amount</th><th>Decision</th></tr></thead>
          <tbody>{report.rows.map(row => <tr key={row.provider + "/" + row.visit}>
            <th scope="row">{row.visit}</th>
            <td>{row.expected?.payer} {money(row.expected?.cents)}</td>
            <td>{row.observed.length ? row.observed.map(line => line.payer + " " + money(line.cents)).join(", ") : "No preview row"}</td>
            <td className={row.hold ? "billing-held" : ""}>{row.reason}<small>{row.completion?.reason}</small></td>
          </tr>)}</tbody>
        </table></div>
      </>}
    </section>
    <BillingRelease key={provider} provider={provider} onChanged={invalidateDecision} evidence={report?.clear ? report.evidence : undefined}
      visits={report?.rows.flatMap(row => row.expected && !row.expected.warranty ? [{visit: row.visit, payer: row.expected.payer}] : []) ?? []} />
    <BillingDecision key={provider + deskRevision} provider={provider} />
    <BillingBatch />
  </main>;
}
