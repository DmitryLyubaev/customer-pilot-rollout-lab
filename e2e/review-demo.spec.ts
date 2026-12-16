import { expect,test,type Page } from "@playwright/test";
import { mkdir,writeFile } from "node:fs/promises";
import { join } from "node:path";
import { execFileSync } from "node:child_process";
import { ReviewLab } from "./review-host";
import { reviewTrace } from "./review-aspire";

const button=(page:Page,name:string)=>page.getByRole("button",{name,exact:true});
async function prepare(page:Page) {
  await button(page,"Import spreadsheet").click();
  await expect(page.getByText("2 new · 0 already present",{exact:true})).toBeVisible();
  await button(page,"Open WL-042").click();
  await button(page,"Load baseline schedules").click();
  await expect(page.getByText(/B1 · Approved synthetic bank source/)).toBeVisible();
  for (const task of ["Cash review","Bank reconciliation","Fee review"]) await button(page,"Submit "+task).click();
  await page.getByLabel("Simulated persona").selectOption("Reviewer Sam");
  for (const task of ["Cash review","Bank reconciliation","Fee review"]) await button(page,"Approve "+task).click();
  await page.getByLabel("Simulated persona").selectOption("Partner");
  await button(page,"Record partner sign-off").click();
  await expect(page.getByText("Sign-off r1 · Current")).toBeVisible();
}

test("review rehearsal reopens two tasks, hands off overdue work and looks up one release across restart",async({page,request})=>{
  test.skip(process.env.REVIEW_TEST!=="1","Start the local review dependencies");
  test.setTimeout(125_000);
  const app=new ReviewLab();
  const traces=process.env.REVIEW_VERIFY_ASPIRE==="1";
  const folder=process.env.REVIEW_EVIDENCE_DIR;
  const save=async(name:string,evidence:object)=>{
    if (folder) await writeFile(join(folder,name),JSON.stringify(evidence,null,2)+"\n");
  };
  try {
    if (folder) await mkdir(folder,{recursive:true});
    await app.start();
    await page.goto(app.origin+"/#review");
    await prepare(page);
    const get=async(path:string,team="wattle",role="sam")=>{
      const response=await request.get(app.origin+"/review-gateway/teams/"+team+path,{headers:{"X-Review-Actor":team+"-"+role}});
      expect(response.ok(),await response.text()).toBeTruthy();
      return response.json();
    };
    const before=await get("");
    await save("before.json",before);
    if(folder) await page.getByRole("heading",{name:"WL-042",exact:true}).locator("..").screenshot({path:join(folder,"before.png")});
    await page.getByLabel("Simulated persona").selectOption("Preparer");
    await button(page,"Replace bank schedule with B2").click();
    await expect(page.getByText("Sign-off r1 · Superseded")).toBeVisible();
    await expect(page.getByText("Release blocked",{exact:true})).toBeVisible();
    const reopened=await get("");
    expect(reopened.cases[0].tasks.map((t:{state:string})=>t.state)).toEqual(["Reopened","Reopened","Approved"]);
    expect(reopened.cases[1]).toEqual(before.cases[1]);
    await save("reopened.json",reopened);
    if(folder) await page.getByRole("heading",{name:"Bank evidence comparison",exact:true}).locator("..").screenshot({path:join(folder,"comparison.png")});

    const explain=JSON.parse(execFileSync(process.execPath,["mcp/review-read.ts","wattle","WL-042",String(app.gatewayPort)],{encoding:"utf8"}));
    expect(explain.references).toEqual(expect.arrayContaining(["B1","B2","F1"]));
    expect(explain.retained).toEqual(["Fee review"]);
    await save("explanation.json",explain);
    for(const task of ["Cash review","Bank reconciliation"]) await button(page,"Submit "+task).click();
    await page.getByLabel("Simulated persona").selectOption("Partner");
    await button(page,"Advance team clock 35 minutes").click();
    await button(page,"Reassign Cash review").click();
    await page.getByLabel("Simulated persona").selectOption("Reviewer Lee");
    await button(page,"Approve Cash review").click();
    await page.getByLabel("Simulated persona").selectOption("Reviewer Sam");
    await button(page,"Approve Bank reconciliation").click();
    await page.getByLabel("Simulated persona").selectOption("Partner");
    await button(page,"Record partner sign-off").click();
    await expect(page.getByText("Sign-off r2 · Current")).toBeVisible();

    await page.getByLabel("Lose release reply after commit").check();
    await button(page,"Release report").click();
    await expect(page.getByText("Receipt unverified.",{exact:false})).toBeVisible();
    await expect(page.getByRole("alert")).toContainText("release outcome unknown");
    const operation=await page.getByLabel("Original operation ID").inputValue();
    const committed=(await get("")).cases[0].receipts[0];
    expect(committed.operation).toBe(operation);
    if (traces) await reviewTrace(operation,false);

    await app.stop();
    await app.start();
    await page.goto(app.origin+"/#review");
    await button(page,"Open WL-042").click();
    await page.getByLabel("Original operation ID").fill(operation);
    await button(page,"Look up release receipt").click();
    await expect(page.getByRole("status").filter({hasText:committed.id})).toBeVisible();
    if (traces) {
      const proof=await reviewTrace(operation,true);
      if(proof) await save("aspire.json",proof);
    }
    const repeat=await request.post(app.origin+"/review-gateway/teams/wattle/WL-042/release",{
      data:{revision:committed.revision,signOff:committed.signOff,operation,loseReply:true},
      headers:{"X-Review-Actor":"wattle-partner"},
    });
    expect(repeat.ok()).toBeTruthy();
    expect(await repeat.json()).toEqual(committed);
    const done=await get("");
    expect(done.cases[0].receipts).toEqual([committed]);
    await save("released.json",done);
  } finally { await app.stop(); }
});

test("second team uses independent UAT, releases once, and can pause without changing the first team",async({page,request})=>{
  test.skip(process.env.REVIEW_TEST!=="1","Start the local review dependencies");
  test.setTimeout(100_000);
  const app=new ReviewLab();
  try {
    await app.start();
    await page.goto(app.origin+"/#review");
    await button(page,"Import spreadsheet").click();
    await expect(page.getByText("2 new · 0 already present",{exact:true})).toBeVisible();
    const wattle=() => request.get(app.origin+"/review-gateway/teams/wattle",{headers:{"X-Review-Actor":"wattle-sam"}}).then(r=>r.json());
    const prior=await wattle();
    await page.getByLabel("Review team").selectOption("banksia");
    await prepare(page);
    await expect(button(page,"Release report")).toBeDisabled();
    await button(page,"Run team UAT").click();
    await expect(page.getByText(/UAT checks.*Foreign persona denied/)).toBeVisible();
    await button(page,"Enable team pilot").click();
    await button(page,"Release report").click();
    await expect(page.getByRole("status").filter({hasText:"Verified release receipt"})).toBeVisible();
    const receipt=await page.getByRole("status").filter({hasText:"Verified release receipt"}).textContent();
    await button(page,"Pause team releases").click();
    await expect(page.getByText("New releases held for this team",{exact:true})).toBeVisible();
    await button(page,"Look up release receipt").click();
    await expect(page.getByRole("status").filter({hasText:receipt!})).toBeVisible();
    expect(await wattle()).toEqual(prior);
  } finally {await app.stop();}
});
