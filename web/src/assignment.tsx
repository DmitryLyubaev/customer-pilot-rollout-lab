import type { Job } from "./field-board";
import type { Run } from "./south";

export type Proposal = { id: string; depot: string; reference: string; original: string; proposed: string;
  jobId: number; reason: string; revision: number; expires: number; mapping: string; eventId: string };

export function Assignment({ job, now, run }: {job: Job; now: number; run: Run}) {
  const review = job.review;
  return <details>
    <summary>Review assignment</summary>
    <form onSubmit={e => {
      e.preventDefault();
      const fields = Object.fromEntries(new FormData(e.currentTarget));
      void run("propose",{reference:job.reference,...fields});
    }}>
      <label>Proposed technician<select name="proposed">
        {["Dee","Ari","Bea","Cam"].filter(t => t !== job.current.technician).map(t => <option key={t}>{t}</option>)}
      </select></label>
      <label>Reason for change<input required name="reason" maxLength={160} /></label>
      <button disabled={now-job.verifiedAt >= 600}>Preview change</button>
    </form>
    {review && <>
      <p>{review.depot} · Job {review.jobId} r{review.revision} · {review.original} → {review.proposed}</p>
      <p>{review.reason} · {now >= review.expires ? "Expired" : "Expires at " + review.expires + "s"}</p>
      {job.approval !== review.id && <button disabled={now >= review.expires}
        onClick={() => run("approve",review,"supervisor")}>Approve exact change</button>}
      {job.approval === review.id && <>
        <p>Supervisor approved</p>
        <button className="primary" disabled={now >= review.expires}
          onClick={() => run("send",{ reference:job.reference, reviewId:review.id })}>Send approved change</button>
      </>}
    </>}
  </details>;
}
