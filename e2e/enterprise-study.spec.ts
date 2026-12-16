import { expect, test, type Locator, type Page } from "@playwright/test";
import { randomUUID } from "node:crypto";
import { mkdir, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { ReviewLab } from "./review-host";
import { readyHarbour, reviewHttp, signNative, unitApi } from "./enterprise-fixture";
import { summarizeStudy, type StudyAttempt } from "../scripts/enterprise-study";

type Variant = StudyAttempt["variant"];
type Steps = {click:(element:Locator)=>Promise<void>;fill:(element:Locator,value:string)=>Promise<void>};
const button=(page:Page,name:string)=>page.getByRole("button",{name,exact:true});

async function run(page:Page, task:string, variant:Variant, execute:(steps:Steps)=>Promise<boolean>):Promise<StudyAttempt> {
  await button(page,"Adoption").click();
  await expect(page.getByRole("heading",{name:"Adoption and outcomes",exact:true})).toBeVisible();
  let steps=0;
  const started=performance.now();
  const correct=await execute({
    click:async element=>{steps++;await element.click();},
    fill:async(element,value)=>{steps++;await element.fill(value);},
  });
  return {task,variant,correct,steps,rework:0,elapsedMs:Math.round(performance.now()-started)};
}

test("matched import, review and recovery paths retain actual browser effort and adverse observations",async({page,request})=>{
  test.skip(process.env.REVIEW_TEST!=="1","Start local Worker dependencies");
  test.setTimeout(130_000);
  const lab=new ReviewLab(true);
  const rows:StudyAttempt[]=[];
  try{
    await lab.start();
    await page.goto(lab.origin+"/#enterprise");
    for(const variant of ["unassisted","assisted"] as const){
      rows.push(await run(page,"Import",variant,async step=>{
        await step.click(button(page,variant==="assisted" ? "Open mapping guidance for KS-052" : "Onboarding"));
        const summary=page.getByText("Legacy mapping revision 1",{exact:true});
        if(variant==="assisted") await expect(summary).toBeFocused();
        if(await summary.evaluate(element=>!element.parentElement?.hasAttribute("open"))) await step.click(summary);
        await step.click(button(page,"Preview transformed rows"));
        const held=page.getByText(/KS-052/).first();
        await expect(held).toBeVisible();
        return /owner/i.test(await held.textContent() ?? "");
      }));
    }
    const api=unitApi(request,lab);
    await readyHarbour(api);
    const accepted=await api.post("acceptance").then(r=>r.json());
    expect((await api.post("supervise",{acceptance:accepted.id,reason:"Approved synthetic study fixtures"})).ok()).toBeTruthy();
    const checkpoint=await api.post("cutover",{action:"begin"}).then(r=>r.json());
    expect((await api.post("cutover",{action:"resume",checkpoint:checkpoint.id})).ok()).toBeTruthy();
    await signNative(request,lab);
    const review=await reviewHttp(request,lab);
    await review("/KR-042/evidence","preparer",{schedule:"B",lines:[{id:"L01",cents:10000},{id:"L02",cents:10000}],reason:"Matched stale review fixture"});
    for(const variant of ["assisted","unassisted"] as const){
      rows.push(await run(page,"Review",variant,async step=>{
        await step.click(button(page,variant==="assisted" ? "Open review guidance for KR-042" : "Review queue"));
        await step.click(button(page,"Open KR-042"));
        await expect(page.getByText("Sign-off r1 · Superseded",{exact:true})).toBeVisible();
        return await page.getByText("Release blocked",{exact:true}).isVisible();
      }));
    }
    const expected=new Map<string,string>();
    const headers={"X-Review-Actor":"harbour-partner"};
    for(const reference of ["KR-043","KR-044"]){
      const signed=await signNative(request,lab,"harbour",reference);
      const operation=randomUUID();
      expected.set(reference,operation);
      const send=await request.post(lab.origin+"/review-gateway/teams/harbour/"+reference+"/release",
        {headers,data:{revision:signed.revision,signOff:signed.id,operation,loseReply:true}});
      expect(send.status()).toBe(503);
    }
    for(const [variant,reference] of [["unassisted","KR-043"],["assisted","KR-044"]] as const){
      rows.push(await run(page,"Recovery",variant,async step=>{
        let operation:string;
        if(variant==="assisted"){
          await step.click(button(page,"Open receipt guidance for "+reference));
          operation=(await page.getByLabel("Synthetic incident report").inputValue()).split(" ").at(-1)!;
        }else{
          await step.click(button(page,"Operations"));
          await step.click(page.getByText("Local failure exercise",{exact:true}));
          operation=(await page.getByText(new RegExp(reference+" · Committed with lost reply")).locator("code").textContent())!;
        }
        await step.click(button(page,"Review queue"));
        await step.click(button(page,"Open "+reference));
        await step.fill(page.getByLabel("Original operation ID"),operation);
        await step.click(button(page,"Look up release receipt"));
        await expect(page.getByRole("status").filter({hasText:"Verified release receipt"})).toBeVisible();
        const row=(await review("","partner")).cases.find((item:{id:string})=>item.id===reference);
        return row.receipts.length===1 && row.receipts[0].operation===expected.get(reference) && operation===expected.get(reference);
      }));
    }
    const report=summarizeStudy(rows);
    expect(report).toHaveLength(3);
    expect(report.find(row=>row.task==="Import")?.deltas.steps).toBe(-1);
    const output=process.env.ENTERPRISE_STUDY_DIR;
    if(output){
      await mkdir(output,{recursive:true});
      await writeFile(join(output,"study.json"),JSON.stringify({method:"Scripted browser paths",participants:0,model:"None",report},null,2)+"\n");
    }
    expect(rows.filter(row=>!row.correct)).toEqual([]);
  }finally{await lab.stop();}
});
