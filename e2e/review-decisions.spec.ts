import { expect,test } from "@playwright/test";
import { ReviewLab } from "./review-host";

test("the old reviewer tab cannot approve B1 after B2 reopens only dependent reviews",async ({page,browser,request})=>{
  test.skip(process.env.REVIEW_TEST!=="1","Start the optional local engagement demo");
  test.setTimeout(105_000);
  const app=new ReviewLab();
  try {
    await app.start();
    const get=async (route:string,actor="wattle-sam")=>{
      const r=await request.get(app.origin+"/review-gateway"+route,{headers:{"X-Review-Actor":actor}});
      expect(r.ok(),await r.text()).toBeTruthy();
      return r.json();
    };
    await page.goto(app.origin+"/#review");
    const button=(name:string)=>page.getByRole("button",{name,exact:true});
    await button("Import spreadsheet").click();
    await expect(page.getByText("2 new · 0 already present",{exact:true})).toBeVisible();
    await button("Open WL-042").click();
    await button("Load baseline schedules").click();
    await expect(page.getByText(/B1 · Approved synthetic bank source/)).toBeVisible();
    for(const task of ["Cash review","Bank reconciliation","Fee review"]) await button("Submit "+task).click();
    const old=await browser.newContext();
    try {
      const oldTab=await old.newPage();
      await oldTab.goto(app.origin+"/#review");
      await oldTab.getByLabel("Simulated persona").selectOption("wattle-sam");
      await oldTab.getByRole("button",{name:"Open WL-042",exact:true}).click();
      const oldApprove=oldTab.getByRole("button",{name:"Approve Cash review",exact:true});
      await expect(oldApprove).toBeEnabled();

      await page.getByLabel("Simulated persona").selectOption("wattle-sam");
      for(const task of ["Cash review","Bank reconciliation","Fee review"]) await button("Approve "+task).click();
      await page.getByLabel("Simulated persona").selectOption("wattle-partner");
      await button("Record partner sign-off").click();
      await expect(page.getByText("Partner sign-off recorded",{exact:true})).toBeVisible();
      const before=await get("/teams/wattle");
      await page.getByLabel("Simulated persona").selectOption("wattle-preparer");
      await button("Replace bank schedule with B2").click();
      await expect(page.getByText("Release blocked",{exact:true})).toBeVisible();
      await expect(page.getByRole("row").filter({hasText:"L01"})).toContainText("A$100.00");
      await expect(page.getByRole("row").filter({hasText:"L02"})).toContainText("A$100.00");
      await expect(page.getByText(/A\$200.00 → A\$200.00 · Total unchanged/)).toBeVisible();
      await expect(page.getByText("Sign-off r1 · Superseded")).toBeVisible();
      await oldApprove.click();
      await expect(oldTab.getByRole("alert")).toContainText("Evidence or assignment moved");
      const after=await get("/teams/wattle");
      const changed=after.cases.find((r:{id:string})=>r.id==="WL-042");
      expect(changed.tasks.map((t:{state:string})=>t.state)).toEqual(["Reopened","Reopened","Approved"]);
      expect(after.cases.find((r:{id:string})=>r.id==="WL-043")).toEqual(before.cases.find((r:{id:string})=>r.id==="WL-043"));
      const foreign=await request.get(app.origin+"/review-gateway/teams/wattle",{headers:{"X-Review-Actor":"banksia-sam"}});
      expect(foreign.status()).toBe(403);
    } finally { await old.close(); }
  } finally { await app.stop(); }
});
