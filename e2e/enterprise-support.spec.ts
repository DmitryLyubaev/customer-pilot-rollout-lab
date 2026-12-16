import { expect, test } from "@playwright/test";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { resolve } from "node:path";
import { freeReviewPort, ReviewLab } from "./review-host";

test("offline investigation uses a scoped read-only MCP source and reports explicit unknowns", async ({request})=>{
  test.skip(process.env.ENTERPRISE_SUPPORT_TEST!=="1","Start the local support verification dependencies");
  test.setTimeout(130_000);
  const port = await freeReviewPort();
  const app = new ReviewLab(true,{PILOT_SUPPORT_PORT: String(port)});
  let child: ReturnType<typeof spawn>|undefined;
  try {
    await app.start();
    const python = process.env.ENTERPRISE_PYTHON ?? (process.platform==="win32" ? resolve(".wrangler/enterprise-py/Scripts/python.exe") : "python3");
    child = spawn(python, ["-m","uvicorn","enterprise_support.app:app","--host","127.0.0.1","--port",String(port)],{
      env:{...process.env, ENTERPRISE_WORKER_PORT:String(app.gatewayPort), LANGSMITH_TRACING:"false", LANGCHAIN_TRACING_V2:"false"},
      stdio:"ignore", windowsHide:true,
    });
    await expect.poll(async()=>fetch("http://127.0.0.1:"+port+"/health").then(r=>r.ok).catch(()=>false),{timeout:15000}).toBe(true);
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
    expect(await review()).toEqual(before);
  } finally {
    if (child && child.exitCode===null && child.signalCode===null) {
      const stopped=once(child,"exit");
      child.kill();
      await stopped;
    }
    await app.stop();
  }
});
