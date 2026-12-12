import { useState } from "react";
import type { Run } from "./south";
import type { Job } from "./field-board";

export type CaseFacts = {
  cases: { id: string }[];
  openCase?: { id: string; opened: number; impact: string; owner?: string; next: string; notes: string[] };
  timeline: { at: number; revision: number; summary: string; eventId: string; traceId?: string; operation?: string }[];
};

export function CaseQueue({ jobs, run, now }: { jobs: Job[]; run: Run; now: number }) {
  const [actor, setActor] = useState("Sam");
  const [error, setError] = useState("");
  async function download(reference:string, id:string) {
    setError("");
    try {
      const res = await fetch("/api/south/case/" + reference + "/" + id,{headers:{"X-Pilot-Role":"operator"}});
      if (!res.ok) throw new Error();
      const link = document.createElement("a");
      link.href = URL.createObjectURL(await res.blob());
      link.download = reference + "-case.json";
      link.click();
      URL.revokeObjectURL(link.href);
    } catch { setError("Unable to export the case. Refresh the desk."); }
  }
  const active = jobs.filter(j => j.openCase).sort((a,b) => a.openCase!.opened - b.openCase!.opened);
  return <section className="panel">
    <div className="panel-heading"><h2>Support queue · {active.length} open</h2>
      <label>Operator<select value={actor} onChange={e => setActor(e.target.value)}><option>Sam</option><option>Lee</option></select></label>
    </div>
    {active.map(job => {
      const issue = job.openCase!;
      const input = { reference:job.reference, caseId:issue.id };
      return <article key={issue.id}>
        <h3>{job.reference} · {issue.owner ?? "Unclaimed"} · {now-issue.opened}s open</h3>
        <p>{issue.impact}. {issue.next}</p>
        {!issue.owner && <button onClick={() => run("claim", input,"operator",actor)}>Claim {job.reference}</button>}
        {issue.owner === actor && <form className="settings" onSubmit={e => {
          e.preventDefault();
          void run("note",{ ...input,note:new FormData(e.currentTarget).get("note") },"operator",actor);
        }}>
          <label>Handover for {job.reference}<input required name="note" maxLength={180}/></label>
          <button>Save note</button>
        </form>}
        {issue.notes.map((note,i) => <p key={i}>{note}</p>)}
      </article>;
    })}
    {error && <p role="alert">{error}</p>}
    {jobs.map(job => <details key={job.reference}>
      <summary>{job.reference} evidence timeline</summary>
      {job.cases.length > 0 && <button onClick={() => download(job.reference,job.cases.at(-1)!.id)}>Export case {job.reference}</button>}
      <ol>{job.timeline.map((line,index) => <li key={index}>
        {line.at}s · {line.summary} · r{line.revision} · event <code>{line.eventId}</code>
        {line.operation && <> · operation <code>{line.operation}</code></>}
        {line.traceId && <> · trace <code>{line.traceId}</code></>}
      </li>)}</ol>
    </details>)}
  </section>;
}
