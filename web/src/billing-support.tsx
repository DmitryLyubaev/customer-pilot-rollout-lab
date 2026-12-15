import { useEffect, useState } from "react";
import { errorMessage, request } from "./shared";
import { draftReply, type BillingFacts } from "./billing-draft";
import type { Pilot } from "./billing-release";

type Incident = { operation: string; visit: string; owner?: string; alerts: number; lastConfirmedAt: string; resolvedAt?: string };
type Detail = BillingFacts & { basis: string; nextStep: string };

export function BillingSupport({ provider, actor, pilot, evidence, update }: {
  provider: string; actor: string; pilot?: Pilot; evidence?: string; update: () => Promise<void>;
}) {
  const base = "/api/billing/" + provider;
  const [incidents, setIncidents] = useState<Incident[]>([]);
  const [draft, setDraft] = useState("");
  const [detail, setDetail] = useState<Detail>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [reason, setReason] = useState("Supervisor reviewed current evidence");
  const headers = { "X-Pilot-Role": "operator", "X-Pilot-Actor": actor };
  const supervisor = { "X-Pilot-Role": "supervisor" };

  useEffect(() => {
    let live = true;
    setDraft("");
    setDetail(undefined);
    void request<Incident[]>(base + "/incidents").then(data => { if (live) setIncidents(data); }).catch(() => {});
    return () => { live = false; };
  }, [base,pilot]);

  async function act(action: () => Promise<unknown>) {
    setBusy(true);
    setError("");
    try { await action(); setIncidents(await request<Incident[]>(base + "/incidents")); }
    catch (e) { setError(errorMessage(e)); }
    finally { setBusy(false); }
  }

  async function explain(visit: string) {
    setDraft("");
    setDetail(undefined);
    const response = await fetch(base + "/support/" + encodeURIComponent(visit), { headers, cache: "no-store" });
    if (!response.ok) throw new Error("Unknown. Evidence unavailable.");
    const facts: Detail = await response.json();
    setDetail(facts);
    setDraft(draftReply(facts));
  }

  return <section className="billing-panel">
    <h2>Support handover</h2>
    <p>Keep the original operation ID. If the partner cannot verify the receipt, keep the case open and retry lookup only.</p>
    <div className="billing-actions">
      <button disabled={busy} onClick={() => void act(() => request(base + "/incidents/sweep",
        { advanceSeconds: 60 }, headers))}>Check for aged receipts</button>
      <label>Decision reason <input maxLength={160} value={reason} onChange={e => setReason(e.target.value)} /></label>
      <button disabled={busy || !reason.trim() || pilot?.control.paused} onClick={() => void act(async () => {
        await request(base + "/control", { action: "Pause", reason },supervisor);
        await update();
      })}>Pause new invoices</button>
      <button disabled={busy || !reason.trim()} onClick={() => void act(async () => {
        await request(base + "/control", { action: "Disable", reason },supervisor);
        await update();
      })}>Disable new billing</button>
      <button disabled={busy || !reason.trim() || !pilot?.control.paused || !evidence} onClick={() => void act(async () => {
        await request(base + "/control", { action: "Resume", reason, evidence },supervisor);
        await update();
      })}>Resume from comparison</button>
    </div>
    {pilot?.control.paused && <p className="billing-held">New invoice issues paused</p>}
    {error && <p role="alert">{error}</p>}
    {incidents.length > 0 && <div className="billing-table"><table>
      <thead><tr><th>Visit</th><th>Incident</th><th>Owner and last confirmed evidence</th><th>Actions</th></tr></thead>
      <tbody>{incidents.map(row => <tr key={row.operation}>
        <th scope="row">{row.visit}</th>
        <td>{row.resolvedAt ? "Resolved" : "Open"} · {row.alerts} alerts</td>
        <td>{row.owner ?? "Unclaimed"}<small>Intent recorded {new Date(row.lastConfirmedAt).toISOString()}</small></td>
        <td><button disabled={busy || !!row.owner || !!row.resolvedAt} onClick={() => void act(() =>
          request(base + "/incidents/claim",{ operation: row.operation },headers))}>Claim {row.visit}</button>{" "}
          <button disabled={busy} onClick={() => void act(() => explain(row.visit))}>Explain {row.visit}</button></td>
      </tr>)}</tbody>
    </table></div>}
    {detail && <div>
      <p><strong>{detail.outcome}</strong> · {detail.basis} {detail.nextStep}</p>
      <label>Simulated reply for review <textarea rows={3} value={draft} onChange={e => setDraft(e.target.value)} /></label>
    </div>}
    {!!pilot?.decisions.length && <details><summary>Decision log and customer retest</summary>
      <ol>{pilot.decisions.map((row, index) => <li key={index}>{row.action} {row.visit} · {row.reason} · {new Date(row.at).toISOString()}</li>)}</ol>
      <p>Ask the supervisor to recheck each payer and amount against the original receipt. For an unknown receipt, provide the operation ID and confirm only the recorded intent.</p>
    </details>}
  </section>;
}
