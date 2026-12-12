import { useEffect, useState } from "react";
import { request, errorMessage } from "./shared";
import { ConflictReview } from "./conflict";

type Visit = { reference: string; depot: string; booking: string; state: string; jobId: number | null; attempts: number };
const root = "/api/rivergum/";

type Alerts = { oldest: { reference: string; depot: string; seconds: number; action: string; traceId: string } | null;
  open: number; total: number };

export function Visits() {
  const [history, setHistory] = useState<{ actor: string; action: string; reference: string; reason: string; recordedAt: string }[]>([]);
  const [counts, setCounts] = useState<{ creates: number; lookups: number; jobs: number }>();
  const [alerts, setAlerts] = useState<Alerts>();
  const [visits, setVisits] = useState<Visit[]>([]);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(true);
  async function refresh() {
    setVisits(await request<Visit[]>(root + "bookings"));
    setAlerts(await request<Alerts>(root + "alerts"));
    setCounts(await request(root + "counts"));
    setHistory(await request(root + "history"));
  }
  async function action(send?: () => Promise<unknown>) {
    setBusy(true);
    setError("");
    try {
      if (send) await send();
      await refresh();
    } catch (reason) { setError(errorMessage(reason)); }
    finally { setBusy(false); }
  }
  useEffect(() => { void action(); }, []);
  return <section className="panel">
    <div className="panel-heading"><h2>Customer bookings</h2>
      <button disabled={busy} onClick={() => action()}>Refresh bookings</button>
    </div>
    {error && <p role="alert" className="text-bad">{error}</p>}
    <p className="small">The simulation drops the reply for RG-N-102 after creating the job. Restart the app and look up that booking.</p>
    <table aria-label="Customer bookings">
      <thead><tr><th>Booking</th><th>Depot</th><th>Booking state</th><th>Dispatch</th><th>Partner simulation</th></tr></thead>
      <tbody>{visits.map(visit => <tr key={visit.reference}>
        <th>{visit.reference}</th><td>{visit.depot}</td><td>{visit.booking}</td>
        <td>{visit.jobId ? "Job " + visit.jobId : visit.state === "Checking" ? "Booking confirmed - checking dispatch" :
          visit.state === "Conflict" ? "Booking confirmed. Contact support before arranging a second visit." :
          visit.state === "Held" ? "Held for manual review. Check with the depot before assigning." : visit.state}
          {visit.state === "Checking" && <button disabled={busy} onClick={() => action(() => request(root + "lookup",
            { reference: visit.reference }, { "X-Pilot-Role": "operator" }))}>Look up job</button>}
        </td>
        <td><button disabled={busy} onClick={() => action(() => request("/api/partner/callback", {
          accountId: "rivergum", bookingReference: visit.reference, partnerEventId: "visit-" + visit.reference, status: "CONFIRMED"
        }))}>{visit.booking === "Pending" ? "Confirm visit" : "Redeliver callback"}</button></td>
      </tr>)}</tbody>
    </table>
    {visits.map(visit => visit.state === "Conflict" && <ConflictReview key={visit.reference}
      reference={visit.reference} refresh={refresh}/>)}
    {counts && <p className="small">Partner requests · {counts.creates} create · {counts.lookups} lookup · {counts.jobs} resulting jobs</p>}
    {history.length > 0 && <details><summary>Review history</summary>
      {history.map(item => <p key={item.recordedAt}>{item.reference} · {item.action} · {item.actor} · {item.reason} · {new Date(item.recordedAt).toLocaleString()}</p>)}
    </details>}
    <h3>Support watch · five-minute warning</h3>
    {alerts && <p>{alerts.open} open · {alerts.total - alerts.open} resolved</p>}
    {alerts?.oldest && <p>{alerts.oldest.depot} · {alerts.oldest.reference} · {alerts.oldest.seconds}s elapsed.
      {" "}{alerts.oldest.action} <code>{alerts.oldest.traceId}</code></p>}
    <div className="actions">{[299, 1, 0].map(seconds => <button key={seconds} disabled={busy} onClick={() =>
      action(() => request(root + "observe", { seconds }, { "X-Pilot-Role": "operator" }))}>
      {seconds ? "Advance " + seconds + "s" : "Check alerts"}</button>)}</div>
  </section>;
}
