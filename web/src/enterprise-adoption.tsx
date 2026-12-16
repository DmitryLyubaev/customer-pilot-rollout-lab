import { useEffect, useState } from "react";
import { enterpriseRequest } from "./enterprise";
import { errorMessage } from "./shared";
import { downloadJson } from "./enterprise-support";

type Counts = {eligible:number;manualTouches:number;rework:number;correctHandoffs:number;blocked:number};
type LegacyBaseline = {seed:string;legacyEvidence:string;start:string;end:string;cohort:string[];counts:Counts;successCriteria:string[]};
type Usage = {workflow:string;eligible:number;started:number;completed:number;people:number;events:number;repeatPeople:number};
type Action = {id:string;workflow:string;kind:string;reference:string;actor:string;role:string;at:string};
type Friction = {reference:string;state:string;resumed:boolean;exports:number;manual:number;hypothesis:string|null};
export type Guide = {id:string;kind:"mapping"|"review"|"receipt";reference:string;explanation:string;
  destination:"onboarding"|"review"|"support";operation?:string};
type Expansion = {unit:string;mode:string;recommendation:string;eligible:boolean;stamp:string;start:string|null;end:string|null;
  metrics:{id:string;label:string;baseline:number|null;target:string;observed:number|null}[];blockers:string[];owner:string;
  nextStep:string;fallback:string;checks:{id:string;expected:string;passed:boolean}[];
  acceptance:{id:string;actor:string;passed:boolean}|null;approval:{actor:string;reason:string}|null};
type Adoption = {unit:string;baseline:LegacyBaseline|null;workflows:Usage[];events:Action[];friction:Friction[];guidance:Guide[];expansion:Expansion};

function ExpansionPanel({report,busy,approval,onApproval,command}: {
  report:Expansion;busy:boolean;approval:string;onApproval:(value:string)=>void;command:(path:string,body:object)=>void;
}) {
  return <section>
    <h3>Expansion decision</h3>
    <p role="status">Recommendation {report.recommendation}</p>
    <p>Active workflow · {report.mode} · Owner {report.owner}</p>
    <p>{report.nextStep}</p>
    <ul>{report.blockers.map((block,index)=><li key={index}>{block}</li>)}</ul>
    <div className="eng-table"><table>
      <caption>Frozen baseline and observed synthetic outcomes</caption>
      <thead><tr>{["Measure","Legacy","Target","Observed"].map(label=><th key={label} scope="col">{label}</th>)}</tr></thead>
      <tbody>{report.metrics.map(metric=><tr key={metric.id}>
        <th scope="row">{metric.label}</th><td>{metric.baseline ?? "No data"}</td><td>{metric.target}</td><td>{metric.observed ?? "No data"}</td>
      </tr>)}</tbody>
    </table></div>
    <details><summary>Acceptance and evidence revision</summary>
      <p>Window · {report.start ?? "Unfrozen"} to {report.end ?? "Unfrozen"}</p>
      <p>Evidence revision <code>{report.stamp}</code></p>
      <ul>{report.checks.map(check=><li key={check.id}>{check.passed ? "Passed" : "Held"} · {check.expected}</li>)}</ul>
      <p>Fallback · {report.fallback}</p>
    </details>
    {report.acceptance && <p>Expansion acceptance {report.acceptance.passed ? "passed" : "held"} · {report.acceptance.actor}</p>}
    {report.unit!=="plains" && <button disabled={busy} onClick={()=>command("/expansion-uat",{})}>Check expansion acceptance</button>}
    {report.eligible && !report.approval && <>
      <label>Expansion decision reason <input value={approval} maxLength={160} onChange={event=>onApproval(event.target.value)} /></label>
      <button disabled={busy || !approval.trim()} onClick={()=>command("/expansion-approve",{stamp:report.stamp,acceptance:report.acceptance?.id,reason:approval})}>
        Record explicit expansion approval
      </button>
    </>}
    {report.approval && <p role="status">Expansion approval recorded by {report.approval.actor} · {report.approval.reason}</p>}
    <button onClick={()=>downloadJson(report.unit+"-expansion",report)}>Download expansion report</button>
  </section>;
}

export function EnterpriseAdoption({unit,follow}:{unit:string;follow:(guide:Guide)=>void}) {
  const [data,setData]=useState<Adoption>();
  const [error,setError]=useState("");
  const [busy,setBusy]=useState(false);
  const [revision,setRevision]=useState(0);
  const [selected,setSelected]=useState("");
  const [reason,setReason]=useState("");
  const [approval,setApproval]=useState("");
  useEffect(()=>{
    const controller=new AbortController();
    void enterpriseRequest<Adoption>(unit,"partner","/adoption",undefined,controller.signal).then(setData).catch(error=>{
      if(!controller.signal.aborted) setError(errorMessage(error));
    });
    return ()=>controller.abort();
  },[unit,revision]);
  async function action(path:string,body:object = {}) {
    setBusy(true);setError("");
    try{
      await enterpriseRequest(unit,"partner",path,body);
      setRevision(value=>value+1);
      return true;
    }catch(error){setError(errorMessage(error));}
    finally{setBusy(false);}
  }
  const baseline=data?.baseline;
  return <section className="eng-card">
    <h2>Adoption and outcomes</h2>
    <button onClick={()=>setRevision(value=>value+1)}>Refresh adoption evidence</button>
    {error && <p role="alert">{error}</p>}
    {data?.expansion && <ExpansionPanel report={data.expansion} busy={busy} approval={approval} onApproval={setApproval}
      command={(path,body)=>void action(path,body)}/>}
    {!!data?.guidance.length && <section>
      <h3>Contextual guidance</h3>
      <ul>{data.guidance.map(guide=><li key={guide.id}>
        <p>{guide.reference} · {guide.explanation}</p>
        <button onClick={()=>follow(guide)}>Open {guide.kind} guidance for {guide.reference}</button>
        <button disabled={busy} onClick={()=>void action("/dismiss-guidance",{id:guide.id})}>Dismiss guidance for {guide.reference}</button>
      </li>)}</ul>
    </section>}
    {!baseline && <>
      <p>Capture and freeze the legacy cohort before reading outcomes.</p>
      <button disabled={busy} onClick={()=>void action("/baseline")}>Freeze legacy cohort</button>
    </>}
    {baseline && <>
      <h3>Frozen legacy cohort</h3>
      <p>Seed {baseline.seed} · {baseline.cohort.join(", ")}</p>
      <p>Simulated reporting window · {baseline.start} to {baseline.end}</p>
      <p>{baseline.counts.eligible} cases · {baseline.counts.manualTouches} manual touches · {baseline.counts.rework} rework ·
        {baseline.counts.correctHandoffs} correct handoffs · {baseline.counts.blocked} blocked</p>
      <ul>{baseline.successCriteria.map(criterion=><li key={criterion}>{criterion}</li>)}</ul>
      <p>Frozen source comparison <code>{baseline.legacyEvidence}</code></p>
      {data && <div className="eng-table"><table>
        <caption>Observed synthetic workflow use</caption>
        <thead><tr>{["Workflow","Eligible","Started","Completed","People","Events","Repeat people"].map(value=><th key={value} scope="col">{value}</th>)}</tr></thead>
        <tbody>{data.workflows.map(row=><tr key={row.workflow}><th scope="row">{row.workflow}</th>
          {[row.eligible,row.started,row.completed,row.people,row.events,row.repeatPeople].map((value,index)=><td key={index}>{value}</td>)}</tr>)}</tbody>
      </table></div>}
      {!!data?.friction.length && <details>
        <summary>Stalls, holds and workarounds</summary>
        <ul>{data.friction.map(row=><li key={row.reference}>
          {row.reference} · {row.state} · {row.resumed ? "Resumed after inactivity" : "No resumption"} · {row.exports} exports · {row.manual} reported detours
          {row.hypothesis && <p>{row.hypothesis}</p>}
        </li>)}</ul>
        <label>Cohort case <select value={selected} onChange={event=>setSelected(event.target.value)}>
          <option value="">Choose one case</option>{data.friction.map(row=><option key={row.reference}>{row.reference}</option>)}
        </select></label>
        <button disabled={busy || !selected} onClick={()=>void action("/usage-action",{
          id:crypto.randomUUID(),reference:selected,kind:"export",reason:"Exported current adoption evidence"
        }).then(saved=>{if(saved) downloadJson(unit+"-case-adoption",{
          unit,baseline,case:data.friction.find(row=>row.reference===selected),
          events:data.events.filter(event=>event.reference===selected)
        });})}>Download case adoption evidence</button>
        <label>Reported manual detour <input value={reason} maxLength={160} onChange={event=>setReason(event.target.value)} /></label>
        <button disabled={busy || !selected || !reason.trim()} onClick={()=>void action("/usage-action",{
          id:crypto.randomUUID(),reference:selected,kind:"manual",reason
        })}>Record manual detour</button>
      </details>}
      {!!data?.events.length && <details><summary>Source events</summary><ol>{data.events.map(event=><li key={event.id}>
        {event.at} · {event.reference} · {event.workflow} · {event.kind} · {event.actor} ({event.role})
      </li>)}</ol></details>}
    </>}
  </section>;
}
