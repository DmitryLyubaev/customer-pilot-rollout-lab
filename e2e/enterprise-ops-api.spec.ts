import { expect, test, type APIRequestContext } from "@playwright/test";
import { LabServer } from "./backend";

function operations(request:APIRequestContext, lab:LabServer, unit="harbour"){
  const root=lab.origin+"/api/enterprise/"+unit;
  const headers={"X-Review-Actor":unit+"-partner"};
  return {
    get:()=>request.get(root+"/operations",{headers}).then(r=>r.json()),
    post:(action:string,data:object={})=>request.post(root+"/"+action,{headers,data}),
    import:()=>request.post(root+"/import",{headers:{"X-Review-Actor":unit+"-preparer"},data:{}}),
    advance:(minutes:number)=>request.post(lab.origin+"/api/engagements/"+unit+"/advance",{headers,data:{minutes}}),
  };
}

test("change correlation displays actual revisions and a scoped control summary",async({request})=>{
  const lab=new LabServer();
  try{
    await lab.start(undefined,{PILOT_ENTERPRISE:"1"});
    const ops=operations(request,lab);
    const version=await request.get(lab.origin+"/api/version").then(response=>response.json());
    const initial=await request.get(lab.origin+"/api/enterprise/harbour",{headers:{"X-Review-Actor":"harbour-partner"}}).then(r=>r.json());
    expect((await ops.post("mapping",{...initial.mapping,amountColumn:"forecast"})).ok()).toBeTruthy();
    expect((await ops.post("policy",{revision:1,deadlineMinutes:40,cashReviewer:"lee",bankNeedsFee:true})).ok()).toBeTruthy();
    expect((await ops.post("observe",{profile:"slow"})).ok()).toBeTruthy();
    const result=(await ops.get()).correlation;
    expect(result).toMatchObject({
      assessment:"Hypothesis",version:version.version,
      control:{unit:"plains",mode:"Legacy",releaseAttempts:0,activeIncident:false},
      markers:expect.arrayContaining([{at:expect.any(String),kind:"Mapping",revision:"2"},{at:expect.any(String),kind:"Policy",revision:"2"}]),
    });
    expect(result.control).not.toHaveProperty("cases");
    expect((await operations(request,lab,"ridge").get()).correlation.control).toBeNull();
  }finally{await lab.stop();}
});

test("related signals share an owned case and one deadline escalation after restart",async({request})=>{
  const lab=new LabServer();
  const start=()=>lab.start(undefined,{PILOT_ENTERPRISE:"1"});
  try{
    await start();
    let ops=operations(request,lab);
    await ops.post("observe",{profile:"slow"});
    await ops.post("observe",{profile:"missing"});
    await ops.post("observe",{profile:"missing"});
    await ops.post("observe",{profile:"slow"});
    const original=(await ops.get()).incident;
    expect(original).toMatchObject({unit:"harbour",status:"Open",severity:"High",owner:"Primary support"});
    expect(original.alerts).toHaveLength(2);
    const act=(action:string,fields:object={})=>ops.post("incident",{id:original.id,action,...fields});
    expect((await act("acknowledge")).ok()).toBeTruthy();
    expect((await act("escalate")).status()).toBe(409);
    await ops.advance(15);
    expect((await act("escalate")).ok()).toBeTruthy();
    expect((await act("handoff",{owner:"Next shift",reason:"Retest the original receipt"})).ok()).toBeTruthy();
    await lab.stop();
    await start();
    ops=operations(request,lab);
    expect((await act("escalate")).ok()).toBeTruthy();
    const current=(await ops.get()).incident;
    expect(current).toMatchObject({id:original.id,owner:"Next shift",status:"Escalated"});
    expect(current.timeline.filter((entry:{kind:string})=>entry.kind==="Escalated")).toHaveLength(1);
    expect((await operations(request,lab,"plains").get()).incident).toBeNull();
    await ops.post("observe",{profile:"normal"});
    expect((await act("resolve",{reason:"Normal samples returned"})).ok()).toBeTruthy();
  }finally{await lab.stop();}
});

test("signal classification separates partner delay, demand and missing telemetry",async({request})=>{
  const lab=new LabServer();
  try{
    await lab.start(undefined,{PILOT_ENTERPRISE:"1"});
    const ops=operations(request,lab);
    const read=async(profile:string)=>{
      const response=await ops.post("observe",{profile});
      expect(response.ok(),await response.text()).toBeTruthy();
      return response.json();
    };
    expect(await read("low-sample")).toMatchObject({classification:"Insufficient samples",alerts:[]});
    const slow=await read("slow");
    expect(slow).toMatchObject({classification:"Slow partner",alerts:[{kind:"Slow partner",notifications:1}]});
    expect((await read("slow")).alerts).toEqual(slow.alerts);
    expect(await read("burst")).toMatchObject({classification:"Demand burst",alerts:[{kind:"Demand burst",notifications:1}]});
    expect(await read("missing")).toMatchObject({classification:"Missing telemetry"});
    expect(await read("normal")).toMatchObject({classification:"Normal",alerts:[]});
    expect((await operations(request,lab,"ridge").get()).signal).toMatchObject({classification:"No observation",alerts:[]});
  }finally{await lab.stop();}
});

test("objectives distinguish exact boundary, sustained breach, recovery and no data",async({request})=>{
  const lab=new LabServer();
  try{
    await lab.start(undefined,{PILOT_ENTERPRISE:"1"});
    const ops=operations(request,lab);
    expect((await ops.post("objectives",{revision:1,windowMinutes:30,verificationPercent:100,backlogMinutes:5,sustainMinutes:2})).status()).toBe(200);
    expect((await ops.import()).ok()).toBeTruthy();
    const check=()=>ops.post("objective-check").then(r=>r.json());
    await ops.advance(5);
    expect(await check()).toMatchObject({backlog:{state:"Healthy",observed:5},verification:{state:"No data",denominator:0}});
    await ops.advance(1);
    expect(await check()).toMatchObject({backlog:{state:"Breaching",observed:6}});
    await ops.advance(2);
    expect(await check()).toMatchObject({backlog:{state:"Breached",observed:8}});
    expect((await ops.post("objectives",{revision:2,windowMinutes:30,verificationPercent:100,backlogMinutes:8,sustainMinutes:2})).ok()).toBeTruthy();
    expect(await check()).toMatchObject({backlog:{state:"Healthy",observed:8}});
    expect((await operations(request,lab,"ridge").get()).objectives.config.revision).toBe(1);
  }finally{await lab.stop();}
});
