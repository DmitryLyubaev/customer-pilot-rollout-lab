import { setTimeout as delay } from "node:timers/promises";

const origin = "http://127.0.0.1:5080";

async function request(path, actor, data) {
  const response=await fetch(origin+path,{
    method:data ? "POST" : "GET", body:data ? JSON.stringify(data) : undefined,
    headers:{"X-Review-Actor":actor,...(data ? {"Content-Type":"application/json"} : {})},
    signal:AbortSignal.timeout(5000),
  });
  const result=await response.json().catch(()=>null);
  if(!response.ok) throw new Error(result?.error ?? `Preparation failed at ${path} (${response.status}).`);
  return result;
}

const unitPath=unit=>"/api/enterprise/"+unit;
const phase=(unit,action,data={},role="partner")=>request(unitPath(unit)+"/"+action,unit+"-"+role,data);

async function prime(unit) {
  let state=await request(unitPath(unit),unit+"-partner");
  if(state.mode==="Frozen" && unit==="harbour"){
    await phase(unit,"cutover",{action:"resume",checkpoint:state.checkpoint.id});
    return;
  }
  if(state.mode!=="Legacy") return;
  if(state.discovery.decisions.some(decision=>decision.critical && !decision.resolution))
    await phase(unit,"discovery",{decision:"held-row-owner",reason:"The intake lead owns held rows"});
  if(unit==="harbour"){
    if(state.mapping.amountColumn==="forecast") await phase(unit,"mapping",{...state.mapping,amountColumn:"gross"});
    const preview=await phase(unit,"map-preview");
    if(preview.holds.some(hold=>hold.source==="KS-052"))
      await phase(unit,"source",{revision:state.sourceRevision,source:"KS-052",correction:"assign-owner"},"preparer");
  }
  state=await request(unitPath(unit),unit+"-partner");
  if(!state.readinessCurrent) await phase(unit,"readiness");
  if(!state.comparisonCurrent) await phase(unit,"parallel");
  await phase(unit,"baseline");
  if(unit==="ridge"){
    await phase(unit,"import",{},"preparer");
    return;
  }
  const uat=await phase(unit,"acceptance");
  await phase(unit,"supervise",{acceptance:uat.id,reason:"Reviewed the current synthetic cutover evidence"});
  const frozen=await phase(unit,"cutover",{action:"begin"});
  await phase(unit,"cutover",{action:"resume",checkpoint:frozen.id});
}

async function signSample() {
  const team="/api/engagements/harbour";
  const reference="/KR-042";
  const read=async()=>(await request(team,"harbour-partner")).cases.find(row=>row.id==="KR-042");
  let row=await read();
  if(row.receipts.some(receipt=>receipt.revision===row.revision)) return false;
  for(const [schedule,lines] of [
    ["B",[{id:"L01",cents:12000},{id:"L02",cents:8000}]],["F",[{id:"F01",cents:2500}]],
  ]){
    if(!row.documents.some(document=>document.schedule===schedule))
      await request(team+reference+"/evidence","harbour-preparer",{schedule,lines,reason:"Synthetic fixture schedule"});
  }
  for(const key of ["cash","reconciliation","fees"]){
    row=await read();
    let task=row.tasks.find(item=>item.id===key);
    if(task.state==="Approved") continue;
    const evidence=[...task.dependencies].sort().map(schedule=>{
      const current=row.documents.findLast(document=>document.schedule===schedule);
      return {schedule,revision:current.revision,digest:current.digest};
    });
    if(task.state!=="Submitted")
      task=await request(team+reference+"/submit","harbour-preparer",{task:key,version:task.version,evidence,reason:"Prepared current fixture"});
    await request(team+reference+"/approve",task.assignee ?? "harbour-sam",{
      task:key,version:task.version,evidence,reason:"Checked current fixture",
    });
  }
  row=await read();
  await request(team+reference+"/sign-off","harbour-partner",{revision:row.revision,reason:"Accepted current fixture"});
  return true;
}

export async function prepareEnterprise() {
  const deadline=Date.now()+45_000;
  let ready=false;
  while(!ready && Date.now()<deadline){
    try{
      ready=(await fetch(origin+"/review-gateway/version",{signal:AbortSignal.timeout(2000)})).ok;
    }catch{ /* Local app or Worker is still starting. */ }
    if(!ready) await delay(250);
  }
  if(!ready) throw new Error("The local enterprise gateway did not become ready.");
  await prime("harbour");
  await prime("ridge");
  const [harbour,ridge]=await Promise.all([
    request(unitPath("harbour"),"harbour-partner"),request(unitPath("ridge"),"ridge-partner"),
  ]);
  if(harbour.mode!=="Pilot" || ridge.mode!=="Legacy") throw new Error("Use reset to restore the intended Harbour pilot and Ridge legacy states.");
  const signed=await signSample();
  console.log(signed ? "Prepared Harbour KR-042 for its first approved release. Ridge remains on legacy."
    : "Harbour KR-042 already has a receipt for this revision. Use reset for a fresh exercise.");
}
