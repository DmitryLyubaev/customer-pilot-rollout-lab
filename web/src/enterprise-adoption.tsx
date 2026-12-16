import { useEffect, useState } from "react";
import { enterpriseRequest } from "./enterprise";
import { errorMessage } from "./shared";

type Counts = {eligible:number;manualTouches:number;rework:number;correctHandoffs:number;blocked:number};
type LegacyBaseline = {seed:string;legacyEvidence:string;start:string;end:string;cohort:string[];counts:Counts;successCriteria:string[]};
type Adoption = {unit:string;baseline:LegacyBaseline|null};

export function EnterpriseAdoption({unit}:{unit:string}) {
  const [data,setData]=useState<Adoption>();
  const [error,setError]=useState("");
  const [busy,setBusy]=useState(false);
  const [revision,setRevision]=useState(0);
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
    }catch(error){setError(errorMessage(error));}
    finally{setBusy(false);}
  }
  const baseline=data?.baseline;
  return <section className="eng-card">
    <h2>Adoption and outcomes</h2>
    <button onClick={()=>setRevision(value=>value+1)}>Refresh adoption evidence</button>
    {error && <p role="alert">{error}</p>}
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
    </>}
  </section>;
}
