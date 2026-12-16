import { expect, test } from "@playwright/test";
import { mkdir,readFile,writeFile } from "node:fs/promises";
import { join } from "node:path";
import { ReviewLab } from "./review-host";
import { readyHarbour, reviewHttp, unitApi } from "./enterprise-fixture";

type Reconcile = {
  legacy:{cohort:string[];observations:{touches:string[];rework:number;correctHandoff:boolean;blocked:boolean}[]};
  evidence:{kind:string;source:string}[];
  friction:{state:string;manual:number}[];
  metrics:{id:string;baseline:number|null;observed:number|null}[];
};

function reconcile(report:Reconcile){
  const {legacy:baseline,evidence:events,friction}=report;
  const observations=baseline.observations;
  const sources=(kind:string)=>new Set(events.filter(item=>item.kind===kind).map(item=>item.source)).size;
  const baselineExpected=[100,observations.flatMap(row=>row.touches).length,observations.reduce((n,row)=>n+row.rework,0),
    observations.filter(row=>row.correctHandoff).length,observations.filter(row=>row.blocked).length];
  const observedExpected=[100*sources("Imported")/baseline.cohort.length,events.length+friction.reduce((n,row)=>n+row.manual,0),
    events.filter(item=>["Reopened","Policy reopening"].includes(item.kind)).length,sources("Sign off"),
    friction.filter(row=>row.state==="Intentional hold").length];
  expect(report.metrics.map(item=>item.baseline)).toEqual(baselineExpected);
  expect(report.metrics.map(item=>item.observed)).toEqual(observedExpected);
  return baselineExpected.map((legacy,index)=>({measure:report.metrics[index]!.id,legacy,observed:observedExpected[index]}));
}

test("Ridge stays held despite complete imports, then earns eligibility without automatic rollout",async({page,request})=>{
  test.skip(process.env.REVIEW_TEST!=="1","Start local Worker dependencies");
  test.setTimeout(130_000);
  const lab=new ReviewLab(true);
  const evidence=process.env.ENTERPRISE_EXPANSION_EVIDENCE_DIR;
  try{
    await lab.start();
    const ridge=unitApi(request,lab,"ridge"), harbour=unitApi(request,lab), plains=unitApi(request,lab,"plains");
    const read=async(unit:string)=>{
      const response=await request.get(lab.origin+"/api/enterprise/"+unit+"/adoption",{headers:{"X-Review-Actor":unit+"-partner"}});
      expect(response.ok(),await response.text()).toBeTruthy();
      return response.json();
    };
    const capture=async(name:string,payload:object)=>{
      if(evidence){
        await mkdir(evidence,{recursive:true});
        await writeFile(join(evidence,name),JSON.stringify(payload,null,2)+"\n");
      }
    };
    if(evidence) await mkdir(evidence,{recursive:true});
    const untouched=await plains.get().then(r=>r.json());
    expect((await read("plains")).expansion).toMatchObject({recommendation:"LIMITED",mode:"Legacy",eligible:false});
    await readyHarbour(harbour);
    await harbour.post("baseline");
    await harbour.post("import",{},"preparer");
    expect((await (await harbour.post("expansion-uat")).json()).passed).toBe(true);
    const harbourReport=await read("harbour");
    expect(harbourReport.expansion).toMatchObject({recommendation:"GO",eligible:true});
    await capture("harbour-reconciliation.json",reconcile(harbourReport.expansion));

    await ridge.post("discovery",{decision:"held-row-owner",reason:"Intake lead owns holds"});
    await ridge.post("readiness");
    const totals=await (await ridge.post("parallel")).json();
    expect(totals.legacyCents).toBe(totals.candidateCents);
    await ridge.post("baseline");
    await ridge.post("import",{},"preparer");
    expect((await (await ridge.post("expansion-uat")).json()).passed).toBe(false);
    const held=await read("ridge");
    expect(held.expansion).toMatchObject({recommendation:"HOLD",mode:"Legacy",eligible:false,blockers:expect.arrayContaining([expect.stringContaining("KS-042")])});
    const checked=reconcile(held.expansion);
    expect(checked[0]?.observed).toBe(100);
    await capture("ridge-reconciliation.json",checked);
    expect((await ridge.post("expansion-approve",{stamp:held.expansion.stamp,reason:"Good aggregate"})).status()).toBe(409);

    await page.setViewportSize({width:390,height:820});
    await page.goto(lab.origin+"/#enterprise");
    await page.getByLabel("Business unit").selectOption("ridge");
    await page.getByRole("button",{name:"Adoption",exact:true}).click();
    await expect(page.getByRole("heading",{name:"Expansion decision"})).toBeVisible();
    await expect(page.getByText("Recommendation HOLD", {exact:true})).toBeVisible();
    const download=page.waitForEvent("download");
    await page.getByRole("button",{name:"Download expansion report",exact:true}).click();
    expect(JSON.parse(await readFile((await (await download).path())!,"utf8"))).toEqual(held.expansion);
    if(evidence) await page.screenshot({path:join(evidence,"ridge-hold.png"),fullPage:true});
    await capture("ridge-hold.json",held.expansion);

    expect((await ridge.post("source",{revision:1,source:"KS-042",correction:"attach-fee"},"preparer")).ok()).toBeTruthy();
    await ridge.post("readiness");
    await ridge.post("parallel");
    const unmaterialized=await (await ridge.post("expansion-uat")).json();
    expect(unmaterialized).toMatchObject({passed:false,checks:expect.arrayContaining([expect.objectContaining({id:"materialized",passed:false})])});
    await ridge.post("import",{},"preparer");
    expect((await (await ridge.post("expansion-uat")).json()).passed).toBe(true);
    const eligible=(await read("ridge")).expansion;
    expect(eligible).toMatchObject({recommendation:"GO",eligible:true,mode:"Legacy",approval:null});
    await capture("ridge-eligible.json",eligible);
    expect((await ridge.post("cutover",{action:"begin"})).status()).toBe(409);
    const newTrial=await (await ridge.post("expansion-uat")).json();
    expect((await ridge.post("expansion-approve",{stamp:eligible.stamp,acceptance:eligible.acceptance.id,reason:"Prior trial"})).status()).toBe(409);
    expect((await ridge.post("expansion-approve",{stamp:eligible.stamp,acceptance:newTrial.id,reason:"Reviewed current synthetic outcomes"})).ok()).toBeTruthy();
    expect((await read("ridge")).expansion).toMatchObject({eligible:true,mode:"Legacy",approval:{actor:"ridge-partner"}});
    const uat=await (await ridge.post("acceptance")).json();
    expect(uat.passed).toBe(true);
    expect((await ridge.post("supervise",{acceptance:uat.id,reason:"Exact candidate verified"})).ok()).toBeTruthy();
    await ridge.post("observe",{profile:"slow"});
    const incident=(await request.get(lab.origin+"/api/enterprise/ridge/operations",{headers:{"X-Review-Actor":"ridge-partner"}}).then(r=>r.json())).incident;
    await ridge.post("observe",{profile:"normal"});
    expect((await ridge.post("incident",{id:incident.id,action:"resolve",reason:"Verified recovery sample"})).ok()).toBeTruthy();
    expect((await read("ridge")).expansion).toMatchObject({eligible:false,approval:null});
    const postRecovery=await (await ridge.post("expansion-uat")).json();
    expect((await ridge.post("expansion-approve",{stamp:postRecovery.stamp,acceptance:postRecovery.id,reason:"Reviewed recovery before expansion"})).ok()).toBeTruthy();
    const postRecoverySupervisor=await (await ridge.post("acceptance")).json();
    expect((await ridge.post("supervise",{acceptance:postRecoverySupervisor.id,reason:"Reviewed recovery and source"})).ok()).toBeTruthy();
    const review=await reviewHttp(request,lab,"ridge");
    await review("/KR-042/evidence","preparer",{schedule:"B",lines:[{id:"B1",cents:10000}],reason:"First bank evidence"});
    await review("/KR-042/evidence","preparer",{schedule:"F",lines:[{id:"F1",cents:2500}],reason:"First fee evidence"});
    expect((await read("ridge")).expansion.stamp).not.toBe(postRecovery.stamp);
    expect((await ridge.get().then(r=>r.json())).decision.outcome).toBe("HOLD");
    expect((await ridge.post("cutover",{action:"begin"})).status()).toBe(409);
    expect((await ridge.post("source",{revision:2,source:"KS-044",correction:"update-amount"},"preparer")).ok()).toBeTruthy();
    expect((await read("ridge")).expansion).toMatchObject({eligible:false,mode:"Legacy",approval:null});
    expect(await plains.get().then(r=>r.json())).toEqual(untouched);
  }finally{await lab.stop();}
});
