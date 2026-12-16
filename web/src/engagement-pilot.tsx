import { useState } from "react";
import { engagementRequest, EngagementRequestError, type Workspace, type Engagement, type ReleaseReceipt } from "./engagement-client";
import { errorMessage } from "./shared";

type Measures = { started:number; completed:number; rework:number; open:number; abandoned:number;
  decisions:number; meanDecisionSeconds:number|null; inactivityHours:number };

export function PilotMeasures({team,actor}: {team:string;actor:string}) {
  const [result,setResult]=useState<Measures>();
  const [error,setError]=useState("");
  return <section className="eng-card">
    <h2>Simulated workflow measures</h2>
    <button onClick={()=>void engagementRequest<Measures>(team,"/measures",undefined,actor).then(value=>{
      setResult(value);setError("");
    }).catch(e=>{setResult(undefined);setError(errorMessage(e));})}>Read team measures</button>
    {error && <p role="alert" className="eng-hold">{error}</p>}
    {result && <dl className="eng-grid">
      <div><dt>Completed / started</dt><dd>{result.completed} / {result.started}</dd></div>
      <div><dt>Open</dt><dd>{result.open}</dd></div>
      <div><dt>Abandoned after {result.inactivityHours}h</dt><dd>{result.abandoned}</dd></div>
      <div><dt>Reopened review tasks</dt><dd>{result.rework}</dd></div>
      <div><dt>Mean submission-to-decision</dt><dd>{result.meanDecisionSeconds ?? "No decisions"}{result.meanDecisionSeconds===null?"":"s"} · {result.decisions} decisions</dd></div>
    </dl>}
  </section>;
}

export function EngagementRelease({team,actor,row,workspace,signOff,onRefresh}: {
  team:string;actor:string;row:Engagement;workspace:Workspace;signOff?:{id:string;revision:number};onRefresh:()=>Promise<void>;
}) {
  const partner=actor.endsWith("-partner");
  const [busy,setBusy]=useState(false);
  const [error,setError]=useState("");
  const [lose,setLose]=useState(false);
  const sessionKey="review-operation/"+team+"/"+row.id;
  const [operation,setOperation]=useState(()=>row.pendingReceiptOperation ?? row.unsentRelease?.operation ?? sessionStorage.getItem(sessionKey) ?? row.receipts.at(-1)?.operation ?? "");
  const [confirmed,setConfirmed]=useState<ReleaseReceipt>();
  const pendingKey=sessionKey+"/unresolved";
  const [holding,setHolding]=useState(()=>sessionStorage.getItem(pendingKey)!==null);
  const pendingReceipt=row.pendingReceiptOperation;
  const lastVerified=row.receipts.findLast(receipt=>workspace.enterprise?.receiptVerifications?.[receipt.operation]);
  const shownReceipt=confirmed ?? lastVerified;
  const unsent=row.unsentRelease?.revision===row.revision && row.unsentRelease?.signOff===signOff?.id ? row.unsentRelease : undefined;
  const locked=workspace.paused || (team!=="wattle" && !workspace.activated);

  async function act(task:()=>Promise<unknown>) {
    setBusy(true);setError("");
    try { await task(); await onRefresh(); }
    catch(e) {setError(errorMessage(e));}
    finally {setBusy(false);}
  }

  function release(id:string=crypto.randomUUID()) {
    setOperation(id);
    sessionStorage.setItem(sessionKey,id);
    sessionStorage.setItem(pendingKey,id);
    setConfirmed(undefined);
    setHolding(true);
    return act(async()=>{
      try {
        const receipt=await engagementRequest<ReleaseReceipt>(team,"/"+row.id+"/release",
          {revision:row.revision,signOff:signOff!.id,operation:id,loseReply:lose},actor);
        setConfirmed(receipt);setHolding(false);setOperation(receipt.operation);
        sessionStorage.setItem(sessionKey,receipt.operation);
        sessionStorage.removeItem(pendingKey);
      } catch (e) {
        if (e instanceof EngagementRequestError && (e.status<500 || e.code==="partner_unavailable")) {
          setHolding(false);
          sessionStorage.removeItem(pendingKey);
          if (e.code==="partner_unavailable") await onRefresh();
        }
        throw e;
      }
    });
  }

  return <section className="eng-card">
    <h2>Team pilot and release receipt</h2>
    <p>{locked ? "New releases held for this team" : "Pilot enabled for this team"}</p>
    {partner && <div className="eng-controls">
      {(team==="wattle" || team==="banksia") && <><button disabled={busy || !signOff || row.id!=="WL-042"} onClick={()=>void act(()=>
        engagementRequest(team,"/uat",{},actor))}>Run team UAT</button>
      <button disabled={busy || !workspace.uat || !locked} onClick={()=>void act(()=>
        engagementRequest(team,"/pilot",{action:"enable",uat:workspace.uat?.id},actor))}>Enable team pilot</button>
      <button disabled={busy || locked} onClick={()=>void act(()=>
        engagementRequest(team,"/pilot",{action:"pause",uat:null},actor))}>Pause team releases</button></>}
      <label><input type="checkbox" checked={lose} onChange={e=>setLose(e.target.checked)} /> Lose release reply after commit</label>
      <button disabled={busy || locked || !signOff || holding || !!pendingReceipt || !!unsent || row.receipts.some(r=>r.revision===row.revision)}
        onClick={()=>void release()}>Release report</button>
      {unsent && <button disabled={busy || locked || !!pendingReceipt || holding} onClick={()=>void release(unsent.operation)}>Retry original unsent release</button>}
    </div>}
    {workspace.uat && <p>UAT checks · {workspace.uat.checks.join(" · ")}</p>}
    <div className="eng-controls">
      <label>Original operation ID <input value={operation} onChange={e=>setOperation(e.target.value.trim())} /></label>
      <button disabled={busy || !operation} onClick={()=>void act(async()=>{
        const receipt=await engagementRequest<ReleaseReceipt>(team,"/"+row.id+"/receipt/"+encodeURIComponent(operation),undefined,actor);
        setConfirmed(receipt);
        if (sessionStorage.getItem(pendingKey)===receipt.operation) {
          sessionStorage.removeItem(pendingKey);
          setHolding(false);
        }
      })}>Look up release receipt</button>
    </div>
    {(holding || pendingReceipt) && <p className="eng-hold">Receipt unverified. Keep the hold and look up the original operation.</p>}
    {error && <p role="alert" className="eng-hold">{error}</p>}
    {shownReceipt && <p role="status">Verified release receipt {shownReceipt.id} for revision {shownReceipt.revision}</p>}
    <p>{row.receipts.length} durable {row.receipts.length===1?"receipt":"receipts"}</p>
  </section>;
}
