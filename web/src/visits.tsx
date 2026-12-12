import { useEffect, useState } from "react";
import { request, errorMessage } from "./shared";

type Visit = { reference: string; depot: string; booking: string; state: string; jobId: number | null; attempts: number };
const root = "/api/rivergum/";

export function Visits() {
  const [visits, setVisits] = useState<Visit[]>([]);
  const [error, setError] = useState("");
  async function refresh() {
    setVisits(await request<Visit[]>(root + "bookings"));
  }
  async function action(send: () => Promise<unknown>) {
    setError("");
    try {
      await send();
      await refresh();
    } catch (reason) { setError(errorMessage(reason)); }
  }
  useEffect(() => { void refresh().catch(reason => setError(errorMessage(reason))); }, []);
  return <section className="panel">
    <div className="panel-heading"><h2>Customer bookings</h2>
      <button onClick={() => action(refresh)}>Refresh bookings</button>
    </div>
    {error && <p role="alert" className="text-bad">{error}</p>}
    <p className="small">The simulation drops the reply for RG-N-102 after creating the job. Restart the app and look up that booking.</p>
    <table aria-label="Customer bookings">
      <thead><tr><th>Booking</th><th>Depot</th><th>Booking state</th><th>Dispatch</th><th>Partner simulation</th></tr></thead>
      <tbody>{visits.map(visit => <tr key={visit.reference}>
        <th>{visit.reference}</th><td>{visit.depot}</td><td>{visit.booking}</td>
        <td>{visit.jobId ? "Job " + visit.jobId : visit.state === "Checking" ? "Booking confirmed - checking dispatch" : visit.state}
          {visit.state === "Checking" && <button onClick={() => action(() => request(root + "lookup",
            { reference: visit.reference }, { "X-Pilot-Role": "operator" }))}>Look up job</button>}
        </td>
        <td><button onClick={() => action(() => request("/api/partner/callback", {
          accountId: "rivergum", bookingReference: visit.reference, partnerEventId: "visit-" + visit.reference, status: "CONFIRMED"
        }))}>{visit.booking === "Pending" ? "Confirm visit" : "Redeliver callback"}</button></td>
      </tr>)}</tbody>
    </table>
  </section>;
}
