import { useEffect, useState } from "react";
import { enterpriseRequest } from "./enterprise";
import { errorMessage } from "./shared";

type Health = {
  backlog:number; oldestMinutes:number|null; unresolved:number; verified:number; attempted:number;
  successRate:number|null; freshnessMinutes:number|null;
  cases:{reference:string; revision:number; pendingMinutes:number|null; unresolved:boolean}[];
};
type Operations = {health:Health};

export function EnterpriseOperations({unit, investigate}: {unit:string; investigate:(reference:string)=>void}) {
  const [ops,setOps]=useState<Operations>();
  const [error,setError]=useState("");
  const [reload,setReload]=useState(0);
  useEffect(()=>{
    const controller=new AbortController();
    setError("");
    void enterpriseRequest<Operations>(unit,"partner","/operations",undefined,controller.signal).then(setOps).catch(error=>{
      if(!controller.signal.aborted) setError(errorMessage(error));
    });
    return ()=>controller.abort();
  },[unit,reload]);
  const health=ops?.health;
  return <section className="eng-card">
    <h2>Service health</h2>
    <button onClick={()=>setReload(value=>value+1)}>Refresh health</button>
    {error && <p role="alert">{error}</p>}
    {!health && !error && <p role="status">Reading unit health</p>}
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

function minutes(value:number|null) {
  return value===null ? "No data" : `${value} simulated minutes`;
}
