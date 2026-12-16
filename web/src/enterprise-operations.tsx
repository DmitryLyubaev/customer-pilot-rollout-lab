import { useEffect, useState } from "react";
import { enterpriseRequest } from "./enterprise";
import { errorMessage } from "./shared";
import { downloadJson } from "./enterprise-support";

type Health = {
  backlog:number; oldestMinutes:number|null; unresolved:number; verified:number; attempted:number;
  successRate:number|null; freshnessMinutes:number|null;
  cases:{reference:string; revision:number; pendingMinutes:number|null; unresolved:boolean}[];
};
type ObjectiveConfig = {revision:number;windowMinutes:number;verificationPercent:number;backlogMinutes:number;sustainMinutes:number};
type Objective = {state:string;observed:number|null;target:number;denominator:number};
type Signal = {classification:string;baseline:{attempts:number;verified:number;p95Minutes:number;minimumSamples:number};
  current:{arrivals:number;attempts:number;verified:number;p95Minutes:number|null}|null;alerts:{id:string;kind:string;notifications:number}[]};
type Incident = {id:string;status:string;severity:string;owner:string;deadline:string;
  timeline:{at:string;actor:string;kind:string;detail:string;reference?:string}[]};
type Correlation = {version:string;assessment:string;markers:{at:string;kind:string;revision:string}[];
  control:{unit:string;mode:string;releaseAttempts:number;activeIncident:boolean}|null};
type Exercise = {setting:{mode:string;paused:boolean};outageLimit:number;slowMilliseconds:number;
  attempts:{reference:string;operation:string;outcome:string}[]};
type IncidentReport = {unit:string;status:string;cause:string;scope:string;impact:string;workaround:string;unresolved:string[];
  customerSummary:string;prevention:{owner:string;action:string};
  recovery:{reference:string;operation:string;receipt:string|null;verified:boolean}[]};
type Operations = {health:Health;signal:Signal;incident:Incident|null;correlation:Correlation;exercise:Exercise;report:IncidentReport|null;objectives:{config:ObjectiveConfig;verification:Objective;backlog:Objective}};

export function EnterpriseOperations({unit, investigate}: {unit:string; investigate:(reference:string)=>void}) {
  const [ops,setOps]=useState<Operations>();
  const [error,setError]=useState("");
  const [reload,setReload]=useState(0);
  const [busy,setBusy]=useState(false);
  const [draft,setDraft]=useState<ObjectiveConfig>();
  const [reason,setReason]=useState("");
  useEffect(()=>{
    const controller=new AbortController();
    setError("");
    void enterpriseRequest<Operations>(unit,"partner","/operations",undefined,controller.signal).then(setOps).catch(error=>{
      if(!controller.signal.aborted) setError(errorMessage(error));
    });
    return ()=>controller.abort();
  },[unit,reload]);
  async function command(path:string,input:object = {}) {
    setBusy(true);
    setError("");
    try{
      await enterpriseRequest(unit,"partner",path,input);
      setDraft(undefined);
      setReload(value=>value+1);
    }catch(error){setError(errorMessage(error));}
    finally{setBusy(false);}
  }
  const health=ops?.health;
  const config=draft ?? ops?.objectives.config;
  return <section className="eng-card">
    <h2>Service health</h2>
    <button onClick={()=>setReload(value=>value+1)}>Refresh health</button>
    {error && <p role="alert">{error}</p>}
    {!health && !error && <p role="status">Reading unit health</p>}
    {ops && config && <details>
      <summary>Service objectives</summary>
      <p>Receipt verification · {ops.objectives.verification.state} · {ops.objectives.verification.denominator} committed samples</p>
      <p>Backlog age · {ops.objectives.backlog.state}</p>
      {([
        ["windowMinutes","Verification window in minutes"],["verificationPercent","Verification percentage target"],
        ["backlogMinutes","Oldest pending limit in minutes"],["sustainMinutes","Sustained breach in minutes"],
      ] as const).map(([key,label])=><label key={key}>{label}<input type="number" min={1} value={config[key]}
        onChange={event=>setDraft({...config,[key]:Number(event.target.value)})} /></label>)}
      <button disabled={busy || !draft} onClick={()=>void command("/objectives",config)}>Save objectives</button>
      <button disabled={busy} onClick={()=>void command("/objective-check")}>Record objective check</button>
    </details>}
    {ops && <details>
      <summary>Synthetic service observations</summary>
      <p role="status">{ops.signal.classification}</p>
      <p>Normal period · {ops.signal.baseline.attempts} attempts · {ops.signal.baseline.p95Minutes} minutes at p95</p>
      {ops.signal.current && <p>Current · {ops.signal.current.arrivals} arrivals · {ops.signal.current.verified}/{ops.signal.current.attempts} verified · p95 {minutes(ops.signal.current.p95Minutes)}</p>}
      {ops.signal.alerts.map(alert=><p key={alert.id}>{alert.kind} · {alert.notifications} notification</p>)}
      {([["normal","Normal"],["slow","Slow partner"],["burst","Demand burst"],["missing","Missing telemetry"],["low-sample","Low sample"]] as const)
        .map(([profile,label])=><button key={profile} disabled={busy} onClick={()=>void command("/observe",{profile})}>{label}</button>)}
    </details>}
    {ops?.incident && <IncidentPanel incident={ops.incident} reason={reason} onReason={setReason}
      busy={busy} act={(action,fields)=>void command("/incident",{id:ops.incident!.id,action,...fields})} />}
    {ops && <details>
      <summary>Local failure exercise</summary>
      <p>{ops.exercise.setting.paused ? "New exercise releases paused" : "New exercise releases allowed"} · {ops.exercise.setting.mode}</p>
      <label>Partner response <select disabled={busy} value={ops.exercise.setting.mode}
        onChange={event=>void command("/exercise",{...ops.exercise.setting,mode:event.target.value})}>
        <option value="off">Normal</option><option value="unavailable">Unavailable before send</option>
        <option value="slow">Slow after commit</option><option value="lost">Lost after commit</option>
      </select></label>
      <button disabled={busy} onClick={()=>void command("/exercise",{...ops.exercise.setting,paused:!ops.exercise.setting.paused})}>
        {ops.exercise.setting.paused ? "Resume exercise releases" : "Pause exercise releases"}</button>
      <button disabled={busy} onClick={()=>void command("/ops-clock",{minutes:15})}>Advance incident clock 15 minutes</button>
      <p>Outage budget · {ops.exercise.outageLimit} attempts for one operation</p>
      <ul>{ops.exercise.attempts.map((attempt,index)=><li key={index}>{attempt.reference} · {attempt.outcome} · <code>{attempt.operation}</code></li>)}</ul>
    </details>}
    {ops && <details>
      <summary>Change correlation · {ops.correlation.assessment}</summary>
      <p>Application {ops.correlation.version} · Timing alone does not establish the cause.</p>
      {ops.correlation.control && <p>Plains control · {ops.correlation.control.mode} · {ops.correlation.control.releaseAttempts} committed releases ·
        {ops.correlation.control.activeIncident ? " active incident" : " no active incident"}</p>}
      <ul>{ops.correlation.markers.map((marker,index)=><li key={index}>
        {marker.at} · {marker.kind} · <code>{marker.revision}</code>
      </li>)}</ul>
    </details>}
    {ops?.report && <IncidentEvidence report={ops.report}/>}
    {health && <>
      <p role="status">{health.backlog} pending cases</p>
      <dl>
        <dt>Oldest pending</dt><dd>{minutes(health.oldestMinutes)}</dd>
        <dt>Unresolved receipts</dt><dd>{health.unresolved}</dd>
        <dt>Receipt verification</dt><dd>{health.successRate===null ? "No data" : `${health.verified}/${health.attempted} · ${Math.round(100*health.successRate)}%`}</dd>
        <dt>Latest workflow evidence</dt><dd>{minutes(health.freshnessMinutes)}</dd>
      </dl>
      {health.cases.length>0 && <div className="eng-table"><table>
        <caption>Scoped workflow evidence</caption>
        <thead><tr><th scope="col">Case</th><th scope="col">Revision</th><th scope="col">State</th><th scope="col">Investigation</th></tr></thead>
        <tbody>{health.cases.map(row=><tr key={row.reference}>
          <th scope="row">{row.reference}</th><td>{row.revision}</td>
          <td>{row.unresolved ? "Unverified receipt" : row.pendingMinutes===null ? "Released" : "Pending"}</td>
          <td><button onClick={()=>investigate(row.reference)}>Investigate {row.reference}</button></td>
        </tr>)}</tbody>
      </table></div>}
    </>}
  </section>;
}

function IncidentPanel({incident,reason,onReason,busy,act}: {incident:Incident;reason:string;onReason:(value:string)=>void;
  busy:boolean;act:(action:string,fields?:object)=>void}) {
  return <section>
    <h3>Current incident</h3>
    <p role="status">{incident.status} · {incident.severity} · {incident.owner}</p>
    <p>Escalation deadline · <time dateTime={incident.deadline}>{incident.deadline}</time> on the simulated clock</p>
    {incident.status!=="Resolved" && <>
      <button disabled={busy} onClick={()=>act("acknowledge")}>Acknowledge</button>
      <button disabled={busy} onClick={()=>act("escalate")}>Check escalation</button>
      <label>Handoff or recovery notes <input maxLength={160} value={reason} onChange={event=>onReason(event.target.value)} /></label>
      <button disabled={busy || !reason.trim()} onClick={()=>act("handoff",{owner:"Next shift",reason})}>Hand off to next shift</button>
      <button disabled={busy || !reason.trim()} onClick={()=>act("resolve",{reason})}>Resolve after retest</button>
    </>}
    <ol>{incident.timeline.map((entry,index)=><li key={index}><time dateTime={entry.at}>{entry.at}</time> · {entry.actor} · {entry.kind} · {entry.detail} {entry.reference && <code>{entry.reference}</code>}</li>)}</ol>
  </section>;
}

function IncidentEvidence({report}:{report:IncidentReport}) {
  return <details>
    <summary>Incident evidence and customer summary</summary>
    <p>{report.scope} · {report.status}</p><p>{report.impact}</p><p>{report.cause}</p><p>{report.workaround}</p>
    {report.recovery.map(item=><p key={item.operation}>{item.reference} · {item.verified ? "Original receipt verified" : "Receipt needs verification"} · <code>{item.operation}</code>{item.receipt && <> · Receipt <code>{item.receipt}</code></>}</p>)}
    {report.unresolved.map(question=><p key={question}>{question}</p>)}
    <p>{report.prevention.owner} · {report.prevention.action}</p>
    <h3>Customer retest</h3><p>{report.customerSummary}</p>
    <button onClick={()=>downloadJson(report.unit+"-incident",report)}>Download incident report</button>
  </details>;
}

function minutes(value:number|null) {
  return value===null ? "No data" : `${value} simulated minutes`;
}
