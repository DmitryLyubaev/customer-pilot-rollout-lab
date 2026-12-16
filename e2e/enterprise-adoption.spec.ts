import { expect, test } from "@playwright/test";
import { LabServer } from "./backend";
import { readyHarbour, signNative, unitApi } from "./enterprise-fixture";

async function adoption(request:import("@playwright/test").APIRequestContext, lab:{origin:string},unit="harbour"){
  const response=await request.get(lab.origin+"/api/enterprise/"+unit+"/adoption",{headers:{"X-Review-Actor":unit+"-partner"}});
  expect(response.ok(),await response.text()).toBeTruthy();
  return response.json();
}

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
