import type { Run } from "./south";
import { Assignment, type Proposal } from "./assignment";
import { CaseQueue, type CaseFacts } from "./case-queue";
export type Visit = { reference: string; booking: string; state: string; jobId: number | null };
export type Job = CaseFacts & {
  change?: { outcome: string; order: { id: string } };
  canReview: boolean; review?: Proposal; approval?: string;
  target: number; lastCheck?: string;
  quarantined?: string;
  reference: string; jobId: number; status: string; source: string; verifiedAt: number; issue?: string;
  current: { technician: string; revision: number; code: string };
};

export function FieldBoard({ jobs, rows, now, run, enabled }: { jobs: Job[]; rows: Visit[]; now: number; run: Run; enabled: boolean }) {
  return <><section aria-label="Field visits" className="south-grid">
    {jobs.map(job => {
      const visit = rows.find(v => v.reference === job.reference);
      return <article key={job.reference} className="panel">
        <div className="panel-heading"><h2>{job.reference}</h2><span className="revision">r{job.current.revision}</span></div>
        <p>Booking {visit?.booking} · Job {visit?.jobId} {visit?.state}</p>
        <h3>{job.current.technician} · {job.status}</h3>
        <p>{job.source} · {now - job.verifiedAt}s ago</p>
        <p className={job.issue ? "text-bad" : "text-good"}>{job.issue ?? "Verify before sending someone else."}</p>
        <details>
          <summary>Simulate technician</summary>
          {job.status === "Assigned" && <button onClick={() => run("move", {
            reference: job.reference, code: "GO", notify: false }, "partner")}>Depart without notification</button>}
          {job.status === "Assigned" && <button onClick={() => run("move", {
            reference: job.reference, code: "TRAVEL", notify: true }, "partner")}>Depart with TRAVEL</button>}
          {["GO","SITE","DONE"].map((code,i) => <button key={code}
            disabled={job.status !== ["Assigned","En route","On site"][i]}
            onClick={() => run("move", { reference: job.reference, code, notify: true }, "partner")}>
            {["Depart","Arrive","Complete"][i]}
          </button>)}
        </details>
        {job.quarantined && <><p>Held event {job.quarantined}</p>
          <button onClick={() => run("replay", { reference: job.reference })}>Replay reviewed event</button></>}
        {job.lastCheck && <p>Last check · {job.lastCheck} {job.target > 0 && "r" + job.target}</p>}
        {job.target > job.current.revision && !job.quarantined && job.change?.outcome !== "Checking" &&
          <button className="primary" onClick={() => run("repair",{ reference:job.reference })}>Recover history</button>}
        {enabled && job.canReview && <Assignment job={job} now={now} run={run}/>}
        {job.change && <p><strong>{job.change.outcome}</strong> · {job.change.outcome === "Refused"
          ? "Partner revision changed. Keep the original technician."
          : job.change.outcome === "Applied" ? "Change verified on the original job." : "Look up the original operation. Do not resend."}</p>}
        {job.change?.outcome === "Checking" && <button className="primary"
          onClick={() => run("receipt",{ reference:job.reference, id:job.change!.order.id })}>Look up change</button>}
      </article>;
    })}
  </section><CaseQueue jobs={jobs} run={run} now={now}/></>;
}
