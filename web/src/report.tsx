type ReportRow = {
  booking: string; jobId: number | null; route: string; observedRoute: string | null;
  outcome: string; reason: string; action: string; owner: string;
};
export type Report = {
  complete: boolean; eligible: boolean; matched: number; expected: number; conflicts: number;
  distinctJobs: number; duplicates: number; exceptions: number; southActive: boolean; rows: ReportRow[];
};

const headings = ["Booking", "Job ID", "Route", "Partner route", "Outcome", "Exception", "Review action", "Next owner"];

function quote(value: string) {
  // Keep operator notes as text when a spreadsheet opens the download.
  const safe = /^[\s]*[=+@-]/.test(value) ? "'" + value : value;
  return '"' + safe.replaceAll('"', '""') + '"';
}

export function NorthReport({ report }: { report: Report }) {
  const rows = report.rows.map(row => [row.booking, String(row.jobId ?? ""), row.route, row.observedRoute ?? "",
    row.outcome, row.reason, row.action, row.owner]);
  const csv = [headings, ...rows].map(fields => fields.map(quote).join(",")).join("\r\n") + "\r\n";
  return <section className="report">
    <h3>North reconciliation</h3>
    <p role="status" className={report.eligible ? "text-good" : "text-bad"}>
      {report.complete ? report.matched + " of " + report.expected + " North bookings matched" : "Incomplete partner read"}
      {" · "}{report.eligible ? "South eligible for its own UAT" : "South blocked"}
    </p>
    <p>{report.conflicts} {report.conflicts === 1 ? "conflict" : "conflicts"} · {report.distinctJobs} distinct jobs · {report.duplicates} duplicate jobs · {report.exceptions} unresolved exceptions · South {report.southActive ? "active" : "manual"}</p>
    <table aria-label="North reconciliation">
      <thead><tr>{headings.map(name => <th key={name}>{name}</th>)}</tr></thead>
      <tbody>{rows.map((cells, index) => <tr key={index} className={cells[4] === "Matched" ? "" : "failed-row"}>
        {cells.map((value, i) => <td key={headings[i]}>{value}</td>)}
      </tr>)}</tbody>
    </table>
    <p className="small">This snapshot reflects the last comparison. Reconcile again after any changes.</p>
    {report.complete && <a download="north-dispatch.csv" href={"data:text/csv;charset=utf-8," + encodeURIComponent(csv)}>Download CSV</a>}
  </section>;
}
