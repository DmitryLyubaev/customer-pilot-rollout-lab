import { expect, test } from "@playwright/test";
import { LabServer } from "./backend";
import { randomUUID } from "node:crypto";
import { readyHarbour, reviewHttp, signNative, unitApi } from "./enterprise-fixture";

async function adoption(request:import("@playwright/test").APIRequestContext, lab:{origin:string},unit="harbour"){
  const response=await request.get(lab.origin+"/api/enterprise/"+unit+"/adoption",{headers:{"X-Review-Actor":unit+"-partner"}});
  expect(response.ok(),await response.text()).toBeTruthy();
  return response.json();
}

test("guidance is scoped, expires with evidence and dismissal never clears a hold",async({request})=>{
  const lab=new LabServer();
  try {
    await lab.start(undefined,{PILOT_ENTERPRISE:"1"});
    const harbour=unitApi(request,lab);
    const before=await harbour.get().then(r=>r.json());
    const initial=await adoption(request,lab);
    const map=initial.guidance.find((item:{kind:string})=>item.kind==="mapping");
    expect(map).toMatchObject({reference:"KS-052",destination:"onboarding"});
    expect((await harbour.post("dismiss-guidance",{id:map.id},"preparer")).status()).toBe(403);
    expect((await harbour.post("dismiss-guidance",{id:map.id})).ok()).toBeTruthy();
    expect((await adoption(request,lab)).guidance).toEqual([]);
    expect(await harbour.get().then(r=>r.json())).toEqual(before);
    await harbour.post("mapping",{...before.mapping,amountColumn:"forecast"});
    const refreshed=await adoption(request,lab);
    expect(refreshed.guidance[0].id).not.toBe(map.id);
    expect((await harbour.post("dismiss-guidance",{id:map.id})).status()).toBe(409);

    await harbour.post("import",{},"preparer");
    await signNative(request,lab);
    const review=await reviewHttp(request,lab);
    await review("/KR-042/evidence","preparer",{schedule:"B",lines:[{id:"L01",cents:10000}],reason:"Updated schedule"});
    expect((await adoption(request,lab)).guidance).toEqual(expect.arrayContaining([expect.objectContaining({
      kind:"review",reference:"KR-042",destination:"review",
    })]));
    expect((await adoption(request,lab,"ridge")).guidance).toEqual([]);
  }finally{await lab.stop();}
});

test("friction separates intentional holds, resumed work and repeated case exports",async({request})=>{
  const lab=new LabServer();
  try {
    await lab.start(undefined,{PILOT_ENTERPRISE:"1"});
    const harbour=unitApi(request,lab);
    await readyHarbour(harbour);
    await harbour.post("baseline");
    await harbour.post("import",{},"preparer");
    const review=await reviewHttp(request,lab);
    await review("/KR-042/evidence","preparer",{schedule:"B",lines:[{id:"L01",cents:12000},{id:"L02",cents:8000}],reason:"Seed B"});
    await review("/KR-042/evidence","preparer",{schedule:"F",lines:[{id:"F01",cents:2500}],reason:"Seed F"});
    await review("/advance","partner",{minutes:50});
    expect((await adoption(request,lab)).friction).toEqual(expect.arrayContaining([
      expect.objectContaining({reference:"KR-042",state:"Stalled",resumed:false}),
      expect.objectContaining({reference:"KR-043",state:"Intentional hold",resumed:false}),
    ]));
    await signNative(request,lab);
    const record={id:randomUUID(),reference:"KR-042",kind:"export",reason:"Reviewed case evidence"};
    const post=()=>harbour.post("usage-action",record);
    expect((await post()).status()).toBe(200);
    expect(await (await post()).json()).toMatchObject({id:record.id});
    expect((await harbour.post("usage-action",{...record,reference:"KR-043"})).status()).toBe(409);
    expect((await harbour.post("usage-action",{...record,id:randomUUID()})).ok()).toBeTruthy();
    expect((await harbour.post("usage-action",{...record,id:randomUUID(),kind:"manual",reason:"Referenced a local paper checklist"})).ok()).toBeTruthy();
    expect((await adoption(request,lab)).friction).toEqual(expect.arrayContaining([expect.objectContaining({
      reference:"KR-042",state:"Review complete",resumed:true,exports:2,manual:1,hypothesis:expect.stringContaining("Hypothesis"),
    })]));
  }finally{await lab.stop();}
});

test("adoption counts real work events and distinct people without counting refresh or replay",async({request})=>{
  const lab=new LabServer();
  try {
    await lab.start(undefined,{PILOT_ENTERPRISE:"1"});
    const harbour=unitApi(request,lab);
    await readyHarbour(harbour);
    expect((await harbour.post("baseline")).ok()).toBeTruthy();
    expect((await harbour.post("import",{},"preparer")).ok()).toBeTruthy();
    await signNative(request,lab);
    const report=await adoption(request,lab);
    expect(report.workflows).toEqual([
      expect.objectContaining({workflow:"Import",eligible:3,started:3,completed:3,people:1,events:3,repeatPeople:1}),
      expect.objectContaining({workflow:"Review",eligible:3,started:1,completed:1,people:3,events:7,repeatPeople:0}),
      expect.objectContaining({workflow:"Recovery",eligible:0,started:0,completed:0,people:0,events:0}),
    ]);
    const ids=report.events.map((event:{id:string})=>event.id);
    expect(new Set(ids).size).toBe(10);
    expect((await harbour.post("import",{},"preparer")).ok()).toBeTruthy();
    expect(await adoption(request,lab)).toEqual(report);
    expect((await adoption(request,lab,"ridge")).events).toEqual([]);
  }finally{await lab.stop();}
});

test("baseline freezes one pre-rollout cohort and its independent denominators",async({request})=>{
  const lab=new LabServer();
  try {
    await lab.start(undefined,{PILOT_ENTERPRISE:"1"});
    const harbour=unitApi(request,lab);
    expect((await harbour.post("baseline")).status()).toBe(409);
    const frozen=(await (await harbour.post("parallel")).json()).id;
    const report=(await (await harbour.post("baseline")).json());
    expect(report).toMatchObject({unit:"harbour",seed:"kestrel-cohort-1",legacyEvidence:frozen,
      cohort:["KS-042","KS-043","KS-044"],
      counts:{eligible:3,manualTouches:11,rework:1,correctHandoffs:2,blocked:1}});
    await harbour.post("source",{revision:1,source:"KS-052",correction:"assign-owner"},"preparer");
    await harbour.post("parallel");
    expect(await (await harbour.post("baseline")).json()).toEqual(report);
    const ridge=await request.get(lab.origin+"/api/enterprise/ridge/adoption",{headers:{"X-Review-Actor":"ridge-partner"}});
    expect(await ridge.json()).toMatchObject({baseline:null});
    expect((await request.get(lab.origin+"/api/enterprise/ridge/adoption",{headers:{"X-Review-Actor":"harbour-partner"}})).status()).toBe(403);
  }finally{await lab.stop();}
});
