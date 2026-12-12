import { useState } from "react";

type Report = {
  id: string; cutoff: number; mode: string; drill: string; clear: boolean; complete: boolean;
  expected: number; distinctJobs: number; exceptions: number; duplicates: number;
  recovered: number; refused: number; applied: number;
  rows: { reference: string; jobId?: number; portal?: string; partner?: string;
    outcome?: string; operation?: string; issue?: string }[];
};

export function Shift() {
  const [report,setReport] = useState<Report>();
  const [busy,setBusy] = useState(false);
  const [failed,setFailed] = useState(false);
  async function compare(drill:string) {
    setBusy(true);
    setFailed(false);
    setReport(undefined);
    try {
      const res = await fetch("/api/south/shift?drill=" + drill,{ cache:"no-store",headers:{ "X-Pilot-Role":"supervisor" } });
      if (!res.ok) throw new Error();
      setReport(await res.json());
    } catch { setFailed(true); }
    finally { setBusy(false); }
  }
  return <section className="panel">
    <div className="panel-heading">
      <h2>Shift handover</h2>
      <button disabled={busy} onClick={() => compare("Healthy")}>Compare shift</button>
    </div>
    <details><summary>Simulate reporting faults</summary>
      <div className="actions">
        <button disabled={busy} onClick={() => compare("Swap")}>Swap two technicians</button>
        <button disabled={busy} onClick={() => compare("Partial")}>Omit final page</button>
      </div>
    </details>
    {failed && <p role="alert">Unable to verify this shift. Hold changes.</p>}
    {report && <>
      <h3 className={report.clear ? "text-good" : "text-bad"}>
        {!report.complete ? "Incomplete" : report.clear ? "Ready for supervisor review" : "Hold for review"}
      </h3>
      <p>Snapshot at {report.cutoff}s · {report.mode} · {report.drill === "Healthy" ? "Dispatcher" : report.drill + " drill"}</p>
      <p>{report.expected} eligible · {report.distinctJobs} jobs · {report.duplicates} duplicates · {report.exceptions} exceptions</p>
      <div style={{ overflowX:"auto" }}><table aria-label="Shift comparison">
        <thead><tr><th>Booking / job</th><th>Portal</th><th>Dispatcher</th><th>Change</th><th>Check</th></tr></thead>
        <tbody>{report.rows.map(row => <tr key={row.reference} className={row.issue ? "failed-row" : ""}>
          <th>{row.reference} / {row.jobId ?? "?"}</th><td>{row.portal ?? "Unknown"}</td><td>{row.partner ?? "Unknown"}</td>
          <td>{row.outcome ?? "None"}</td><td>{row.issue ?? "Matched"}</td>
        </tr>)}</tbody>
      </table></div>
      <p>{report.recovered} recovered · {report.refused} refused · {report.applied} applied</p>
      <a download="south-shift.json" href={"data:application/json;charset=utf-8," + encodeURIComponent(JSON.stringify(report,null,2))}>
        Download shift
      </a>
    </>}
  </section>;
}
