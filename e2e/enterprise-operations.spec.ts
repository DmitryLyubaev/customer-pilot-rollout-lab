import { expect, test } from "@playwright/test";
import { ReviewLab } from "./review-host";

test("the operator sees scoped health and can open the matching support report", async ({page,request})=>{
  test.skip(process.env.REVIEW_TEST!=="1","Start the local Worker dependencies");
  test.setTimeout(120_000);
  const lab=new ReviewLab(true);
  try {
    await lab.start();
    const root=lab.origin+"/review-gateway/enterprise/harbour";
    const partner={"X-Review-Actor":"harbour-partner"};
    const response=await request.get(root+"/operations",{headers:partner});
    expect(response.status()).toBe(200);
    expect(await response.json()).toMatchObject({health:{backlog:0,oldestMinutes:null,unresolved:0,
      verified:0,attempted:0,successRate:null,freshnessMinutes:null}});
    expect((await request.get(root+"/operations",{headers:{"X-Review-Actor":"ridge-partner"}})).status()).toBe(403);
    expect((await request.get(root+"/operations",{headers:{"X-Review-Actor":"harbour-preparer"}})).status()).toBe(403);
    expect((await request.post(root+"/import",{headers:{"X-Review-Actor":"harbour-preparer"},data:{}})).ok()).toBeTruthy();
    await page.goto(lab.origin+"/#enterprise");
    await page.getByRole("button",{name:"Operations"}).click();
    await expect(page.getByText("10 pending cases", {exact:true})).toBeVisible();
    await page.getByRole("button",{name:"Investigate KR-042",exact:true}).click();
    await expect(page.getByLabel("Synthetic incident report")).toHaveValue(/Harbour KR-042/i);
    await page.getByLabel("Business unit").selectOption("ridge");
    await page.getByRole("button",{name:"Operations"}).click();
    await expect(page.getByText("0 pending cases", {exact:true})).toBeVisible();
  } finally {
    await lab.stop();
  }
});
