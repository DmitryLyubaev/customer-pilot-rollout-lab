import { expect, test } from "@playwright/test";
import { LabServer } from "./backend";
import { unitApi } from "./enterprise-fixture";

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
