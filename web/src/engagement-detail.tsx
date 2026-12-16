import { useState } from "react";
import { engagementRequest, type Engagement, type EvidenceRef, type Task, type Workspace } from "./engagement-client";
import { errorMessage } from "./shared";
import { EngagementRelease } from "./engagement-pilot";

const aud = (value: number | null) => value === null ? "Absent" : "A$" + (value / 100).toFixed(2);
const bank = [{ id:"L01",cents:12000 },{ id:"L02",cents:8000 }];
const changed = [{ id:"L01",cents:10000 },{ id:"L02",cents:10000 }];
const fee = [{ id:"F01",cents:2500 }];
type Explanation = {draft:string;rulesOnly:string;certainty:string};

export function EngagementDetail({team,actor,row,onBack,onRefresh,workspace,layout}: {
  team:string;actor:string;row:Engagement;onBack:()=>void;onRefresh:()=>Promise<void>;workspace:Workspace;layout:"baseline"|"guided";
}) {
  const [busy,setBusy] = useState(false);
  const [error,setError] = useState("");
  const [draft,setDraft] = useState<{snapshot:string;explanation:Explanation}>();
  const [reason,setReason] = useState("Checked the displayed engagement evidence");
  const preparer=actor.endsWith("-preparer"), partner=actor.endsWith("-partner");
  const reviewer=actor.endsWith("-sam") || actor.endsWith("-lee");
  const approval = row.signOffs?.findLast(signoff=>signoff.revision===row.revision);
  const explanationSnapshot = JSON.stringify([
    row.revision,
    row.documents.map(doc=>[doc.revision,doc.digest]),
    row.tasks.map(task=>[task.id,task.version]),
  ]);
  const currentExplanation = draft?.snapshot===explanationSnapshot ? draft.explanation : undefined;

  async function act(action?:()=>Promise<unknown>) {
    setBusy(true);
    setError("");
    try { await action?.(); await onRefresh(); }
    catch(e) {setError(errorMessage(e));}
    finally {setBusy(false);}
  }

  function send(action:string,body:object) {
    return engagementRequest(team,"/"+row.id+"/"+action,body,actor);
  }

  function refs(task:Task): EvidenceRef[] {
    return (task.dependencies ?? []).slice().sort().flatMap(schedule=>{
      const revision=row.documents?.findLast(d=>d.schedule===schedule);
      return revision ? [{schedule,revision:revision.revision,digest:revision.digest}] : [];
    });
  }

  const compare=row.comparison;
  const held=workspace.paused || (team!=="wattle" && !workspace.activated);
  const overdue = partner && Date.parse(workspace.now) >= Date.parse(row.due)
    ? row.tasks.find(task => task.state !== "Approved") : undefined;
  return <>
    <section className="eng-card">
      <button onClick={onBack}>Back to queue</button>
      <h2>{row.id}</h2>
      <p>{row.owner} · Due {row.due.slice(0,10)} · Source {row.source}</p>
      <p>Spreadsheet status <strong>{row.legacyStatus}</strong>. Imported for history.</p>
      <p>Engagement revision {row.revision} · <strong className={approval && !held ? "" : "eng-hold"}>
        {approval && !held ? "Partner sign-off recorded" : "Release blocked"}
      </strong></p>
      {error && <p role="alert" className="eng-hold">{error}</p>}
      <div className="eng-controls">
        <label>Decision reason <input value={reason} maxLength={160} onChange={e=>setReason(e.target.value)} /></label>
        <button disabled={busy} onClick={()=>void act()}>Refresh review</button>
        {preparer && <><button disabled={busy || !!row.documents?.length} onClick={()=>void act(async()=>{
          await send("evidence",{schedule:"B",lines:bank,reason:"Approved synthetic bank source"});
          await send("evidence",{schedule:"F",lines:fee,reason:"Approved synthetic fee source"});
        })}>Load baseline schedules</button>
        <button disabled={busy || row.documents?.findLast(d=>d.schedule==="B")?.revision!=="B1"}
          onClick={()=>void act(()=>send("evidence",{schedule:"B",lines:changed,reason:"Substituted bank schedule"}))}>
          Replace bank schedule with B2</button></>}
        {partner && <><button disabled={busy || !reason.trim() || row.tasks.some(t=>t.state!=="Approved") || !!approval}
          onClick={()=>void act(()=>send("sign-off",{revision:row.revision,reason}))}>Record partner sign-off</button>
          <button disabled={busy} onClick={()=>void act(()=>engagementRequest(team,"/advance",{minutes:35},actor))}>
            Advance team clock 35 minutes</button></>}
      </div>
      {layout === "guided" && overdue && <aside className="eng-next" aria-label="Next review action">
        <p><strong>{overdue.label} is overdue</strong> · Current reviewer {overdue.assignee ?? team+"-sam"}</p>
        <button onClick={()=>document.getElementById("review-task-"+overdue.id)?.focus()}>Go to overdue review</button>
      </aside>}
      <div className="eng-grid">{row.tasks.map(task => <article key={task.id} tabIndex={-1} id={"review-task-"+task.id}>
        <h3>{task.label}</h3>
        <p><strong>{task.state}</strong></p>
        <p>{refs(task).map(ref=>ref.revision).join(", ") || "Evidence dependencies incomplete"} · {task.assignee ?? team+"-sam"}</p>
        {preparer && <button disabled={busy || !reason.trim() || !refs(task).length || ["Approved","Submitted"].includes(task.state)}
          onClick={()=>void act(()=>send("submit",{task:task.id,version:task.version,evidence:refs(task),reason}))}>Submit {task.label}</button>}
        {reviewer && <button disabled={busy || !reason.trim() || task.state!=="Submitted" || actor!==(task.assignee ?? team+"-sam")}
          onClick={()=>void act(()=>send("approve",{task:task.id,version:task.version,evidence:refs(task),reason}))}>Approve {task.label}</button>}
        {partner && task.state!=="Approved" && Date.parse(workspace.now)>=Date.parse(row.due) &&
          <button disabled={busy || !reason.trim()} onClick={()=>void act(()=>send("reassign",
            {task:task.id,version:task.version,to:task.assignee===team+"-lee"?team+"-sam":team+"-lee",reason}))}>
            Reassign {task.label}</button>}
      </article>)}</div>
    </section>
    <EngagementRelease key={team+"/"+row.id} team={team} actor={actor} row={row}
      workspace={workspace} signOff={approval} onRefresh={onRefresh} />
    {compare && <section className="eng-card">
      <h2>Bank evidence comparison</h2>
      <p>{aud(compare.beforeTotal)} → {aud(compare.afterTotal)} · {compare.beforeTotal===compare.afterTotal?"Total unchanged":"Total changed"}</p>
      <div className="eng-table"><table><caption>Changed allocation lines</caption>
        <thead><tr><th>Stable line</th><th>{compare.beforeRevision}</th><th>{compare.afterRevision}</th></tr></thead>
        <tbody>{compare.rows.map(line=><tr key={line.id}><th scope="row">{line.id}</th><td>{aud(line.before)}</td><td>{aud(line.after)}</td></tr>)}</tbody>
      </table></div>
      {compare.rows.length===0 && <p>No allocation difference.</p>}
    </section>}
    <section className="eng-card">
      <h2>Evidence and decisions</h2>
      <ul>{row.documents?.map(doc=><li key={doc.revision}>{doc.revision} · {doc.reason} · {doc.uploader} <code>{doc.digest.slice(0,12)}</code></li>)}</ul>
      <ul>{row.signOffs?.map(record=><li key={record.id}>Sign-off r{record.revision} · {record.id===approval?.id?"Current":"Superseded"}</li>)}</ul>
      <ol>{row.history?.map(event=><li key={event.id}>{event.action} {event.task} · {event.actor} · {new Date(event.at).toISOString()} · {event.reason}</li>)}</ol>
      <button disabled={busy} onClick={()=>void act(async()=>{
        const explanation=await engagementRequest<Explanation>(team,"/"+row.id+"/explanation",undefined,actor);
        setDraft({snapshot:explanationSnapshot,explanation});
      })}>Read evidence explanation</button>
      {currentExplanation && <div>
        <p><strong>Simulated draft for human review · {currentExplanation.certainty}</strong> {currentExplanation.draft}</p>
        <p>Rules-only summary · {currentExplanation.rulesOnly}</p>
      </div>}
      <small>Simulated team clock {workspace.now}</small>
    </section>
  </>;
}
