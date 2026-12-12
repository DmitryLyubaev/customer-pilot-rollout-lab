import type { Run } from "./south";
export type Visit = { reference: string; booking: string; state: string; jobId: number };
export type Job = {
  reference: string; jobId: number; status: string; source: string; verifiedAt: number; issue?: string;
  current: { technician: string; revision: number; code: string };
};

export function FieldBoard({ jobs, rows, now, run }: { jobs: Job[]; rows: Visit[]; now: number; run: Run }) {
  return <section aria-label="Field visits" className="south-grid">
    {jobs.map(job => {
      const visit = rows.find(v => v.reference === job.reference);
      return <article key={job.reference} className="panel">
        <div className="panel-heading"><h2>{job.reference}</h2><span className="revision">r{job.current.revision}</span></div>
        <p>Booking {visit?.booking} · Job {visit?.jobId} {visit?.state}</p>
        <h3>{job.current.technician} · {job.status}</h3>
        <p>{job.source} · {now - job.verifiedAt}s ago</p>
        <p className={job.issue ? "text-bad" : "text-good"}>{job.issue ?? "Verify before sending someone else."}</p>
      </article>;
    })}
  </section>;
}
