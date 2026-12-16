import { expect, test } from "@playwright/test";
import { spawn } from "node:child_process";
import { randomBytes } from "node:crypto";
import { once } from "node:events";
import { resolve } from "node:path";
import { freeReviewPort, ReviewLab } from "./review-host";

test("offline investigation uses a scoped read-only MCP source and reports explicit unknowns", async ({request,page})=>{
  test.skip(process.env.ENTERPRISE_SUPPORT_TEST!=="1","Start the local support verification dependencies");
  test.setTimeout(130_000);
  const port = await freeReviewPort();
  const token=randomBytes(32).toString("hex");
  const app = new ReviewLab(true,{PILOT_SUPPORT_PORT: String(port), PILOT_SUPPORT_TOKEN:token});
  let child: ReturnType<typeof spawn>|undefined;
  try {
    await app.start();
    const python = process.env.ENTERPRISE_PYTHON ?? (process.platform==="win32" ? resolve(".wrangler/enterprise-py/Scripts/python.exe") : "python3");
    child = spawn(python, ["-m","uvicorn","enterprise_support.app:app","--host","127.0.0.1","--port",String(port)],{
      env:{...process.env, PILOT_SUPPORT_TOKEN:token, ENTERPRISE_WORKER_PORT:String(app.gatewayPort), LANGSMITH_TRACING:"false", LANGCHAIN_TRACING_V2:"false"},
      stdio:"ignore", windowsHide:true,
    });
    await expect.poll(async()=>fetch("http://127.0.0.1:"+port+"/health").then(r=>r.ok).catch(()=>false),{timeout:15000}).toBe(true);
    expect((await request.post("http://127.0.0.1:"+port+"/investigate",{data:{unit:"harbour",report:"Harbour KR-042 blocked"}})).status()).toBe(403);
    const root=app.origin+"/review-gateway/enterprise/harbour";
    const imported=await request.post(root+"/import",{headers:{"X-Review-Actor":"harbour-preparer"},data:{}});
    expect(imported.ok()).toBeTruthy();
    const headers={"X-Review-Actor":"harbour-partner"};
    const review=()=>request.get(app.origin+"/review-gateway/teams/harbour",{headers}).then(r=>r.json());
    const before=await review();
    const investigation=await request.post(root+"/investigate",{headers,data:{report:"Harbour KR-042 has a blocked report"}});
    expect(investigation.status()).toBe(200);
    expect(await investigation.json()).toMatchObject({evidence:{
      unit:"harbour", reference:"KR-042", receipts:[], missingDependencies:expect.arrayContaining(["B","F"]),
      unknowns:[],
    }});
    const ambiguity=await request.post(root+"/investigate",{headers,data:{report:"Harbour or Ridge KR-042 has a blocked report"}});
    expect(await ambiguity.json()).toMatchObject({evidence:null,draft:{reference:null}});
    const absent=await request.post(root+"/investigate",{headers,data:{report:"Harbour KR-099 has a blocked report"}});
    expect(await absent.json()).toMatchObject({evidence:null,unknowns:["Scoped evidence unavailable"]});
    expect((await request.get(root+"/evidence/KR-042",{headers:{"X-Review-Actor":"ridge-partner"}})).status()).toBe(403);
    await page.goto(app.origin+"/#enterprise");
    await page.getByRole("button",{name:"Investigate a case"}).click();
    await page.getByLabel("Synthetic incident report").fill("Harbour KR-042 has a blocked report");
    await page.getByRole("button",{name:"Read scoped evidence"}).click();
    await expect(page.getByRole("heading",{name:"Supported diagnosis"})).toBeVisible();
    await page.getByText("Customer update and technical escalation").click();
    await expect(page.getByRole("heading",{name:"Customer update",exact:true})).toBeVisible();
    await expect(page.getByRole("heading",{name:"Technical escalation",exact:true})).toBeVisible();
    await expect(page.getByText(/References · review\/harbour\/KR-042/)).toBeVisible();
    expect(await review()).toEqual(before);
    const download = page.waitForEvent("download");
    await page.getByRole("button",{name:"Download customer draft"}).click();
    expect((await download).suggestedFilename()).toBe("customer-update.json");
    const corrected=await request.post(root+"/source",{headers:{"X-Review-Actor":"harbour-preparer"},data:{revision:1,source:"KS-042",correction:"update-amount"}});
    expect(corrected.ok(),await corrected.text()).toBeTruthy();
    const conflict=await request.post(root+"/investigate",{headers,data:{report:"Harbour KR-042 has a blocked report"}});
    const conflicting=await conflict.json();
    expect(conflicting).toMatchObject({diagnosis:{code:"unknown"},evidence:{conflicts:[expect.stringContaining("imported source differs")]}});
    const unsupported=await request.post(root+"/remediation",{headers,data:{
      reference:"KR-042",stamp:conflicting.evidence.stamp,action:"manual_review",decision:"Accepted",reason:"Attempt to bypass a conflict",
    }});
    expect(unsupported.status()).toBe(409);
    const evidenceDir=process.env.ENTERPRISE_SUPPORT_EVIDENCE_DIR;
    if(evidenceDir) await page.screenshot({path:resolve(evidenceDir,"support-audiences.png"),fullPage:true});
  } finally {
    if (child && child.exitCode===null && child.signalCode===null) {
      const stopped=once(child,"exit");
      child.kill();
      await stopped;
    }
    await app.stop();
  }
});
