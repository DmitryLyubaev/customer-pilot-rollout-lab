import { expect, test } from "@playwright/test";
import { randomUUID } from "node:crypto";
import { mkdir, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { ReviewLab } from "./review-host";
import { readyHarbour, reviewHttp, signNative, unitApi } from "./enterprise-fixture";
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
    await api.post("acceptance");
    const decision=await api.get().then(r=>r.json());
    expect((await api.post("supervise",{candidate:decision.decision.candidate,acceptance:decision.acceptance.id,reason:"Approved synthetic fixture"})).ok()).toBeTruthy();
    const freeze=await api.post("cutover",{action:"begin"}).then(r=>r.json());
    expect((await api.post("cutover",{action:"resume",checkpoint:freeze.id})).ok()).toBeTruthy();
    const first=await signNative(request,lab);
    const older=randomUUID();
    const configure=async(mode:string,paused=false)=>{
      const response=await api.post("exercise",{mode,paused});
      expect(response.ok(),await response.text()).toBeTruthy();
    };
    const send=(signoff:{revision:number;id:string},operation:string)=>request.post(path()+"/release",
      {headers,data:{revision:signoff.revision,signOff:signoff.id,operation}});
    await configure("unavailable");
    for(let attempt=0;attempt<3;attempt++) expect((await send(first,older)).status()).toBe(attempt<2 ? 503 : 409);
    expect((await health()).exercise.attempts).toHaveLength(2);
    await configure("slow");
    const start=performance.now();
    const firstReply=await send(first,older);
    expect(firstReply.ok()).toBeTruthy();
    expect(performance.now()-start).toBeGreaterThanOrEqual(350);
    const original=await firstReply.json();
    const second=await signNative(request,lab,"harbour","KR-042",11000);
    const current=randomUUID();
    expect((await api.post("observe",{profile:"slow"})).ok()).toBeTruthy();
    await configure("lost",true);
    expect((await send(second,current)).status()).toBe(409);
    await configure("lost");
    expect((await send(second,current)).status()).toBe(503);
    expect((await health()).health.unresolved).toBe(1);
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
    const recovered=await health();
    expect(recovered.health).toMatchObject({unresolved:0,verified:2,attempted:2});
    const get=await reviewHttp(request,lab);
    const row=(await get("","partner")).cases.find((item:{id:string})=>item.id==="KR-042");
    expect(row.receipts.map((receipt:{operation:string})=>receipt.operation)).toEqual([older,current]);
    expect(row.receipts[0]).toEqual(original);
    expect(await (await send(second,current)).json()).toEqual(row.receipts[1]);
    if(traces){
      const proof=await reviewTrace(current,true);
      if(folder && proof){
        await mkdir(folder,{recursive:true});
        await writeFile(join(folder,"enterprise-recovery-aspire.json"),JSON.stringify(proof,null,2)+"\n");
      }
    }
  }finally{await lab.stop();}
});
