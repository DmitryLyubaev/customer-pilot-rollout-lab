import { expect,test } from "@playwright/test";
import { mkdir,writeFile } from "node:fs/promises";
import { join } from "node:path";
import { ReviewLab } from "./review-host";

test("matched simulated usability tasks preserve a safe outcome and count keyboard effort",async ({page,request})=>{
  test.skip(process.env.REVIEW_TEST!=="1","Start the local engagement demo dependencies");
  test.setTimeout(120_000);
  const app=new ReviewLab();
  const measurements=[];
  try {
    await app.start();
    for (const [team,layout] of [["wattle","baseline"],["banksia","guided"]] as const) {
      const root=app.origin+"/review-gateway/teams/"+team;
      const headers=(role:string)=>({"X-Review-Actor":team+"-"+role});
      const get=async(path:string,role="sam")=>{
        const r=await request.get(root+path,{headers:headers(role)});
        expect(r.ok(),await r.text()).toBeTruthy();
        return r.json();
      };
      const post=async(path:string,role:string,data:object)=>{
        const r=await request.post(root+path,{headers:headers(role),data});
        expect(r.ok(),await r.text()).toBeTruthy();
        return r.json();
      };
      const fixture=await get("/fixture","preparer");
      await post("/import","preparer",{csv:fixture.csv,dryRun:false});
      await post("/WL-042/evidence","preparer",{schedule:"B",reason:"Initial bank",lines:[{id:"L01",cents:12000},{id:"L02",cents:8000}]});
      await post("/WL-042/evidence","preparer",{schedule:"F",reason:"Initial fees",lines:[{id:"F01",cents:2500}]});
      for (const id of ["cash","reconciliation","fees"]) {
        const row=(await get("")).cases[0];
        const task=row.tasks.find((item:{id:string})=>item.id===id);
        const document=row.documents.find((doc:{schedule:string})=>doc.schedule===task.dependencies[0]);
        const evidence=[{schedule:document.schedule,revision:document.revision,digest:document.digest}];
        const submitted=await post("/WL-042/submit","preparer",{task:id,version:task.version,evidence,reason:"Prepared"});
        await post("/WL-042/approve","sam",{task:id,version:submitted.version,evidence,reason:"Reviewed"});
      }
      await post("/WL-042/sign-off","partner",{revision:1,reason:"Partner accepted the first pack"});
      const uat=await post("/uat","partner",{});
      await post("/pilot","partner",{action:"enable",uat:uat.id});
      await post("/WL-042/evidence","preparer",{schedule:"B",reason:"Replaced bank schedule",lines:[{id:"L01",cents:10000},{id:"L02",cents:10000}]});
      await post("/advance","partner",{minutes:35});

      await page.goto(app.origin+"/#review");
      await page.getByLabel("Review team").selectOption(team);
      await page.getByLabel("Simulated persona").selectOption(team+"-partner");
      await page.getByLabel("Review layout").selectOption(layout);
      const start=performance.now();
      await page.getByRole("button",{name:"Open WL-042",exact:true}).click();
      await expect(page.getByText("Release blocked",{exact:true})).toBeVisible();
      await expect(page.getByRole("button",{name:"Release report",exact:true})).toBeDisabled();
      const card=(name:string)=>page.locator(".eng-grid article").filter({has:page.getByRole("heading",{name,exact:true})});
      for(const name of ["Cash review","Bank reconciliation"]) await expect(card(name)).toContainText("Reopened");
      await expect(card("Fee review")).toContainText("Approved");
      await expect(card("Fee review")).toContainText("F1");
      const decision=performance.now();

      await page.getByRole("button",{name:"Back to queue",exact:true}).focus();
      const target=page.getByRole("button",{name:"Reassign Cash review",exact:true});
      let handoffActions=0;
      if (layout==="guided") {
        await page.getByRole("button",{name:"Go to overdue review",exact:true}).click();
        handoffActions++;
        await expect(card("Cash review")).toBeFocused();
      }
      while(handoffActions<18 && !await target.evaluate(element=>element===document.activeElement)) {
        await page.keyboard.press("Tab");
        handoffActions++;
      }
      await expect(target).toBeFocused();
      await page.keyboard.press("Enter");
      handoffActions++;
      await expect(card("Cash review")).toContainText(team+"-lee");
      const end=performance.now();
      measurements.push({layout,team,engagement:"WL-042",handoffActions,decisionMilliseconds:Math.round(decision-start),
        elapsedMilliseconds:Math.round(end-start),
        releaseHeld:true,affectedIdentified:2,feeRetained:true,correctHandoff:true,firstIncorrectDecision:null,
        prompts:0,missedSteps:0,unsafeAttempts:0,finalOutcome:"Correct reassignment while release held"});
    }
    expect(measurements[1]!.handoffActions).toBeLessThan(measurements[0]!.handoffActions);
    const dir=process.env.REVIEW_EVIDENCE_DIR;
    if (dir) {
      await mkdir(dir,{recursive:true});
      await writeFile(join(dir,"usability.json"),JSON.stringify({simulated:true,timing:"Browser automation wall time",measurements},null,2)+"\n");
    }
  } finally {await app.stop();}
});
