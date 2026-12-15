import { useEffect, useState } from "react";
import { errorMessage, request } from "./shared";
import { BillingSupport } from "./billing-support";

export type Receipt = { invoiceId: string; operation: string; line: { visit: string; payer: string; cents: number; currency: string } };
export type Attempt = { operation: string; state: string; receipt?: Receipt; order: { line: { visit: string } } };
export type Pilot = { control: { activeVisit?: string; approval?: string; paused: boolean }; attempts: Attempt[];
  decisions: { action: string; visit?: string; at: string; reason: string }[] };
type Approval = { id: string; order: { visit: string }; evidence: string };
type VisitOption = { visit: string; payer: string };
const supervisor = { "X-Pilot-Role": "supervisor" };


export function BillingRelease({ provider, evidence, visits, onChanged }: { provider: string; evidence?: string; visits: VisitOption[]; onChanged: () => void }) {
  const base = "/api/billing/" + provider;
  const [pilot, setPilot] = useState<Pilot>();
  const [actor, setActor] = useState("Lee");
  const operator = { "X-Pilot-Role": "operator", "X-Pilot-Actor": actor };
  const [visit, setVisit] = useState("FIN-101");
  const [reason, setReason] = useState("Verified against the approved work order");
  const [approval, setApproval] = useState<Approval>();
  const [loseReply, setLoseReply] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    let live = true;
    void request<Pilot>(base + "/status").then(state => { if (live) setPilot(state); }).catch(() => {});
    return () => { live = false; };
  }, [base]);

  const selected = approval?.order.visit === visit && (approval.evidence === evidence ||
    (pilot?.control.approval === approval.id && pilot.control.activeVisit === visit)) ? approval : undefined;

  async function act(action: () => Promise<unknown>) {
    setError("");
    setBusy(true);
    try { await action(); }
    catch (e) { setError(errorMessage(e)); }
    finally {
      onChanged();
      try { setPilot(await request<Pilot>(base + "/status")); }
      catch (e) { setError(errorMessage(e)); }
      setBusy(false);
    }
  }

  return <>
  <section className="billing-panel">
    <h2>Release one reviewed invoice</h2>
    <p>Approve the comparison for a specific visit, then activate and issue it.</p>
    <div className="billing-actions">
      <label>Billable visit <select value={visit} onChange={e => setVisit(e.target.value)}>
        {!visits.some(row => row.visit === visit) && <option value={visit}>{visit}</option>}
        {visits.map(row => <option key={row.visit} value={row.visit}>{row.visit} · {row.payer}</option>)}
      </select></label>
      <label>Review reason <input maxLength={160} value={reason} onChange={e => setReason(e.target.value)} /></label>
      <button disabled={busy || !evidence || !visits.some(row => row.visit === visit) || !reason.trim()}
        onClick={() => void act(async () => setApproval(await request<Approval>(base + "/approve", { visit, evidence, reason }, supervisor)))}>
        Approve reviewed invoice
      </button>
      <button disabled={busy || !selected || pilot?.control.paused} onClick={() =>
        void act(() => request(base + "/activate", { visit, approval: selected!.id }, supervisor))}>Activate selected visit</button>
      <button disabled={busy || !selected || pilot?.control.approval !== selected.id || pilot.control.paused}
        onClick={() => void act(async () => {
          await request(base + "/issue", { visit, approval: selected!.id, loseReply }, supervisor);
          setLoseReply(false);
        })}>Issue invoice</button>
      <label><input type="checkbox" checked={loseReply} onChange={e => setLoseReply(e.target.checked)} /> Lose reply after commit</label>
      <label>Operator persona <select value={actor} onChange={e => setActor(e.target.value)}>
        <option>Lee</option><option>Sam</option>
      </select></label>
      <button disabled={busy} onClick={() => void act(async () => {})}>Refresh invoice desk</button>
    </div>
    {error && <p role="alert">{error}</p>}
    {pilot?.control.activeVisit && <p>Active visit <strong>{pilot.control.activeVisit}</strong></p>}
    {pilot?.attempts.length ? <div className="billing-table"><table>
      <thead><tr><th>Visit</th><th>Operation</th><th>Receipt</th><th>Recovery</th></tr></thead>
      <tbody>{pilot.attempts.map(item => <tr key={item.operation}>
        <th scope="row">{item.order.line.visit}</th><td>{item.operation}</td>
        <td>{item.receipt ? item.receipt.invoiceId : "Unresolved"}</td>
        <td>{!item.receipt && <button disabled={busy} onClick={() => void act(() => request(base + "/lookup",
          { visit: item.order.line.visit, operation: item.operation }, operator))}>Look up original receipt</button>}</td>
      </tr>)}</tbody>
    </table></div> : <p>No invoice intents.</p>}
  </section>
  <BillingSupport provider={provider} actor={actor} pilot={pilot} evidence={evidence}
    update={async () => { onChanged(); setPilot(await request<Pilot>(base + "/status")); }} />
  </>;
}
