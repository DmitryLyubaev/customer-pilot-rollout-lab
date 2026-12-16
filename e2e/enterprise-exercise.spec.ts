import { expect, test } from "@playwright/test";
import { randomUUID } from "node:crypto";
import { mkdir, readFile, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { ReviewLab } from "./review-host";
import { readyHarbour, reconcileExpansion, reviewHttp, signNative, unitApi } from "./enterprise-fixture";
import { reviewTrace } from "./review-aspire";

test("the incident exercise caps failed sends and recovers only the current receipt across restart",async({page,request})=>{
  test.skip(process.env.REVIEW_TEST!=="1","Start local Worker dependencies");
  test.setTimeout(130_000);
  const lab=new ReviewLab(true);
  const traces=process.env.REVIEW_VERIFY_ASPIRE==="1";
  const folder=process.env.ENTERPRISE_OPS_EVIDENCE_DIR;
  const headers={"X-Review-Actor":"harbour-partner"};
  const path=()=>lab.origin+"/review-gateway/teams/harbour/KR-042";
  const health=()=>request.get(lab.origin+"/review-gateway/enterprise/harbour/operations",{headers}).then(r=>r.json());
  try{
    await lab.start();
    let api=unitApi(request,lab);
    await readyHarbour(api);
    await api.post("baseline");
    await api.post("acceptance");
    const decision=await api.get().then(r=>r.json());
    expect((await api.post("supervise",{candidate:decision.decision.candidate,acceptance:decision.acceptance.id,reason:"Approved synthetic fixture"})).ok()).toBeTruthy();
    const freeze=await api.post("cutover",{action:"begin"}).then(r=>r.json());
    expect((await api.post("cutover",{action:"resume",checkpoint:freeze.id})).ok()).toBeTruthy();
    const first=await signNative(request,lab);
    let older:string;
    const configure=async(mode:string,paused=false)=>{
      const response=await api.post("exercise",{mode,paused});
      expect(response.ok(),await response.text()).toBeTruthy();
    };
    const send=(signoff:{revision:number;id:string},operation:string)=>request.post(path()+"/release",
      {headers,data:{revision:signoff.revision,signOff:signoff.id,operation}});
    await configure("unavailable");
    await page.goto(lab.origin+"/#enterprise");
    await page.getByRole("button",{name:"Review queue",exact:true}).click();
    await page.getByLabel("Simulated persona").selectOption("Partner");
    await page.getByRole("button",{name:"Open KR-042",exact:true}).click();
    await page.getByRole("button",{name:"Release report",exact:true}).click();
    const retry=page.getByRole("button",{name:"Retry original unsent release",exact:true});
    await expect(retry).toBeEnabled();
    older=await page.getByLabel("Original operation ID").inputValue();
    expect(await (await send(first,randomUUID())).json()).toMatchObject({code:"retry_original"});
    await retry.click();
    await expect(page.getByRole("alert")).toContainText("before sending");
    expect((await send(first,older)).status()).toBe(409);
    expect((await health()).exercise.attempts).toHaveLength(2);
    await configure("slow");
    const start=performance.now();
    await retry.click();
    await expect(page.getByRole("status").filter({hasText:"Verified release receipt"})).toBeVisible();
    const observedResponseMs=Math.round(performance.now()-start);
    expect(observedResponseMs).toBeGreaterThanOrEqual(350);
    const original=await request.get(path()+"/receipt/"+older,{headers}).then(r=>r.json());
    const second=await signNative(request,lab,"harbour","KR-042",11000);
    const current=randomUUID();
    expect((await api.post("observe",{profile:"normal"})).ok()).toBeTruthy();
    await configure("lost",true);
    expect((await send(second,current)).status()).toBe(409);
    await configure("lost");
    expect((await send(second,current)).status()).toBe(503);
    expect((await health()).health.unresolved).toBe(1);
    for(const replay of [current,randomUUID()]) {
      const refused=await send(second,replay);
      expect(refused.status()).toBe(409);
      expect(await refused.json()).toMatchObject({code:"unverified_receipt"});
    }
    const advice=await request.get(lab.origin+"/api/enterprise/harbour/adoption",{headers}).then(r=>r.json());
    expect(advice.guidance).toEqual(expect.arrayContaining([expect.objectContaining({kind:"receipt",operation:current})]));
    const third=await signNative(request,lab,"harbour","KR-042",10000);
    const blocked=await send(third,randomUUID());
    expect(blocked.status()).toBe(409);
    expect(await blocked.json()).toMatchObject({code:"unverified_receipt"});
    if(traces) await reviewTrace(current,false);
    await lab.stop();
    await lab.start();
    api=unitApi(request,lab);
    expect((await request.get(path()+"/receipt/"+older,{headers})).ok()).toBeTruthy();
    expect((await health()).health.unresolved).toBe(1);

    await page.goto(lab.origin+"/#enterprise");
    await page.getByRole("button",{name:"Review queue",exact:true}).click();
    await page.getByRole("button",{name:"Open KR-042",exact:true}).click();
    await page.getByLabel("Original operation ID").fill(current);
    await page.getByRole("button",{name:"Look up release receipt"}).click();
    await expect(page.getByRole("status").filter({hasText:"Verified release receipt"})).toBeVisible();
    await configure("off");
    const incident=(await health()).incident;
    expect((await api.post("incident",{id:incident.id,action:"resolve",reason:"An old normal sample is insufficient"})).status()).toBe(409);
    expect((await api.post("observe",{profile:"normal"})).ok()).toBeTruthy();
    expect((await api.post("incident",{id:incident.id,action:"resolve",reason:"Customer can verify the original report"})).ok()).toBeTruthy();
    const recovered=await health();
    expect(recovered.health).toMatchObject({unresolved:0,verified:2,attempted:2});
    const get=await reviewHttp(request,lab);
    const row=(await get("","partner")).cases.find((item:{id:string})=>item.id==="KR-042");
    expect(row.receipts.map((receipt:{operation:string})=>receipt.operation)).toEqual([older,current]);
    expect(row.receipts[0]).toEqual(original);
    expect(await (await send(second,current)).json()).toEqual(row.receipts[1]);
    expect(recovered.report).toMatchObject({unit:"harbour",status:"Resolved",cause:expect.stringContaining("lost reply"),
      recovery:[{reference:"KR-042",operation:current,receipt:row.receipts[1].id,verified:true}]});
    await page.getByRole("button",{name:"Operations",exact:true}).click();
    await page.getByText("Incident evidence and customer summary",{exact:true}).click();
    const download=page.waitForEvent("download");
    await page.getByRole("button",{name:"Download incident report"}).click();
    const file=await (await download).path();
    expect(JSON.parse(await readFile(file!,"utf8"))).toEqual(recovered.report);
    expect((await (await api.post("expansion-uat")).json()).passed).toBe(true);
    const handover=await request.get(lab.origin+"/api/enterprise/harbour/adoption",{headers}).then(r=>r.json());
    expect(handover.expansion).toMatchObject({recommendation:"GO",mode:"Pilot",eligible:true});
    const reconciliation=reconcileExpansion(handover.expansion);
    if(process.env.ENTERPRISE_EXPANSION_EVIDENCE_DIR){
      const destination=process.env.ENTERPRISE_EXPANSION_EVIDENCE_DIR;
      await mkdir(destination,{recursive:true});
      await writeFile(join(destination,"harbour-decision.json"),JSON.stringify(handover.expansion,null,2)+"\n");
      await writeFile(join(destination,"harbour-reconciliation.json"),JSON.stringify(reconciliation,null,2)+"\n");
    }
    if(traces){
      const proof=await reviewTrace(current,true);
      if(folder && proof){
        await mkdir(folder,{recursive:true});
        await writeFile(join(folder,"incident-report.json"),JSON.stringify(recovered.report,null,2)+"\n");
        await writeFile(join(folder,"local-timing.json"),JSON.stringify({observedResponseMs, injectedDelayMs:350, simulatedEscalationMinutes:15},null,2)+"\n");
        await page.screenshot({path:join(folder,"incident-report.png"),fullPage:true});
        await writeFile(join(folder,"enterprise-recovery-aspire.json"),JSON.stringify(proof,null,2)+"\n");
      }
    }
  }finally{await lab.stop();}
});
