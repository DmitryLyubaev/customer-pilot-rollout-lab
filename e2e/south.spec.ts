import { test, expect } from "@playwright/test";
import { LabServer } from "./backend.js";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";

test("real stdio MCP client reads only South support facts and preserves state", async ({ page }) => {
  const server = new LabServer(true);
  const client = new Client({ name: "field-audit", version: "1.0.0" });
  await server.start();
  try {
    await prepare(server);
    const reference = "RG-S-202";
    await post(server,"move",{reference,code:"GO",notify:false},"partner");
    await post(server,"check",{seconds:600,fault:"Healthy"});
    const read = async () => (await page.request.get(server.origin + "/api/south")).json();
    const before = await read();
    await client.connect(new StdioClientTransport({ command: process.execPath,
      args: ["mcp/server.ts",new URL(server.origin).port] }));
    const names = (await client.listTools()).tools.map(t => t.name).sort();
    expect(names).toEqual(["explain_assignment_block","get_job_timeline"]);
    for (const name of names) {
      const answer = await client.callTool({ name, arguments:{ reference } });
      expect(answer.isError).toBeFalsy();
      expect(JSON.stringify(answer.content)).toContain("Missing update");
      for (const out of ["RG-N-101","RG-S-201","JUN-104","../assign"]) {
        expect((await client.callTool({ name, arguments:{ reference:out } })).isError).toBe(true);
      }
    }
    for (const name of ["reassign","acknowledge","replay"]) {
      const denied = await client.callTool({ name,arguments:{ reference } }).then(r=>r.isError,()=>true);
      expect(denied).toBe(true);
    }
    expect(await read()).toEqual(before);
  } finally { await client.close(); await server.stop(); }
});

test("South repair resumes after a real restart with an overlapping page", async ({ page }) => {
  const server = new LabServer(true);
  await server.start();
  try {
    await prepare(server);
    const reference = "RG-S-202";
    for (const code of ["GO","SITE","DONE"]) await post(server,"move",{ reference,code,notify:false },"partner");
    await post(server,"check",{ seconds:600, fault:"Healthy" });
    await post(server,"repair",{ reference,overlap:false,omit:false });
    await server.stop();
    await server.start();
    await page.goto(server.origin + "/#south");
    await expect(page.getByText("Ari · On site")).toBeVisible();
    await post(server,"repair",{ reference,overlap:true,omit:false });
    await page.getByRole("button",{name:"Refresh desk"}).click();
    await expect(page.getByText("Ari · Completed")).toBeVisible();
    const desk = await (await page.request.get(server.origin + "/api/south")).json();
    expect(desk.state.jobs[0].applied).toHaveLength(3);
  } finally { await server.stop(); }
});

test("South stale tab cannot approve and lost assignment survives process restart", async ({ page, context }) => {
  const server = new LabServer(true);
  await server.start();
  try {
    await prepare(server);
    const reference = "RG-S-204";
    const input = { reference, proposed: "Dee", reason:"Cover shift" };
    const first = await post(server,"propose",input);
    const stale = await context.newPage();
    await stale.goto(server.origin + "/#south");
    const tile = stale.getByRole("article").filter({ hasText: reference });
    await tile.getByText("Review assignment").click();
    await expect(tile.getByText(/Cover shift/)).toBeVisible();
    const next = await post(server,"propose",{...input,reason:"Revised cover"});
    await tile.getByText("Approve exact change").click();
    await expect(stale.getByRole("alert")).toContainText("fresh review");
    expect((await page.request.post(server.origin + "/api/south/approve",{
      data: next,headers:{"X-Pilot-Role":"operator"}
    })).status()).toBe(403);
    await post(server,"approve",next,"supervisor");
    const op = await post(server,"send",{reference,reviewId:next.id});
    await server.stop();
    await server.start();
    await page.goto(server.origin + "/#south");
    await page.getByRole("button",{name:"Look up change"}).click();
    await expect(page.getByText("Dee · Assigned")).toBeVisible();
    const after = (await (await page.request.get(server.origin + "/api/south")).json()).state.jobs[2];
    expect(after.jobId).toBe(first.jobId);
    expect(after.change.order.id).toBe(op);
    expect(after.change.outcome).toBe("Applied");
  } finally { await server.stop(); }
});

test("case download verifies offline and rejects a changed timeline", async ({page}) => {
  const server = new LabServer(true);
  await server.start();
  try {
    await prepare(server);
    await post(server,"move",{reference:"RG-S-202",code:"GO",notify:false},"partner");
    await post(server,"check",{seconds:600,fault:"Healthy"});
    await page.goto(server.origin + "/#south");
    await page.getByText("RG-S-202 evidence timeline").click();
    const ready = page.waitForEvent("download");
    await page.getByText("Export case RG-S-202").click();
    const file = await (await ready).path();
    await server.stop();
    const { readFile, writeFile } = await import("node:fs/promises");
    const { spawnSync } = await import("node:child_process");
    const verify = () => spawnSync(process.execPath,["scripts/check-case.mjs",file]);
    expect(verify().status).toBe(0);
    const bundle = JSON.parse(await readFile(file,"utf8"));
    bundle.files["timeline.json"] += " ";
    await writeFile(file,JSON.stringify(bundle));
    expect(verify().status).toBe(1);
  } finally { await server.stop(); }
});

test("South supervisor sees two swapped rows and a partial read, then a stale decision fails closed", async ({page}) => {
  const server = new LabServer(true);
  await server.start();
  try {
    await post(server,"quick",{},"supervisor");
    await post(server,"check",{seconds:600,fault:"Healthy"});
    await post(server,"repair",{reference:"RG-S-202"});
    await page.goto(server.origin + "/#south");
    await page.getByText("Simulate reporting faults").click();
    await page.getByText("Swap two technicians").click();
    await expect(page.getByRole("cell",{ name:"Technician or field revision differs" })).toHaveCount(2);
    await page.getByLabel("Shift decision reason").fill("Initial review");
    const proceed = page.getByRole("button",{name:"Continue South"});
    await expect(proceed).toBeDisabled();
    await page.getByText("Omit final page").click();
    await expect(page.getByRole("heading",{name:"Incomplete"})).toBeVisible();
    await expect(proceed).toBeDisabled();
    await page.getByText("Compare shift").click();
    await expect(proceed).toBeEnabled();
    await post(server,"move",{ reference:"RG-S-203",code:"GO",notify:false },"partner");
    await proceed.click();
    await expect(page.getByRole("alert")).toContainText("Compare again");
    expect((await page.request.post(server.origin + "/api/south/decision",{
      data:{ action:"Rollback", reason:"Wrong role" },headers:{"X-Pilot-Role":"operator"}
    })).status()).toBe(403);
  } finally { await server.stop(); }
});

test("South invalidates the shift report on a failed check and on desk refresh", async ({page}) => {
  const server = new LabServer(true);
  await server.start();
  try {
    await prepare(server);
    await page.goto(server.origin + "/#south");
    const button = (name:string) => page.getByRole("button",{name,exact:true});
    const reason = page.getByLabel("Shift decision reason");
    const download = page.getByRole("link",{name:"Download shift"});
    const ready = page.getByRole("heading",{name:"Ready for supervisor review"});
    const proceed = button("Continue South");
    async function compareClean() {
      await button("Compare shift").click();
      await expect(ready).toBeVisible();
      await expect(download).toBeVisible();
      await reason.fill("Review original visits");
      await expect(proceed).toBeEnabled();
    }
    async function verifyInvalidation() {
      await expect(page.getByRole("heading",{name:"Support queue · 3 open"})).toBeVisible();
      await expect(ready).toBeHidden();
      await expect(download).toBeHidden();
      await expect(page.getByRole("table",{name:"Shift comparison"})).toBeHidden();
      await reason.fill("Wait for a fresh check");
      await expect(proceed).toBeDisabled();
      await expect(button("Hold changes")).toBeEnabled();
    }

    await compareClean();
    await button("Simulate failed check").click();
    await verifyInvalidation();
    await button("Compare shift").click();
    await expect(page.getByRole("heading",{name:"Hold for review"})).toBeVisible();
    await expect(page.getByText(/Exceptions 3/)).toBeVisible();
    await expect(proceed).toBeDisabled();

    await button("Check now").click();
    await expect(page.getByRole("heading",{name:"Support queue · 0 open"})).toBeVisible();
    await compareClean();
    // Another operator changed the evidence without advancing the simulated clock.
    await post(server,"check",{seconds:0,fault:"Offline",force:true});
    await button("Refresh desk").click();
    await verifyInvalidation();
  } finally { await server.stop(); }
});

async function post(server: LabServer, path: string, body: object, role = "operator") {
  const response = await fetch(server.origin + "/api/south/" + path, {
    headers: { "X-Pilot-Role": role, "Content-Type": "application/json" },
    method: "POST", body: JSON.stringify(body)
  });
  expect(response.status, path).toBeLessThan(300);
  return response.json();
}

async function prepare(server: LabServer) {
  await post(server,"prepare",{},"supervisor");
  const { id } = await post(server,"preview",{ name: "Standard" });
  await post(server,"accept",{ mapId:id, depot:"South", reason:"Shadow log agrees" },"supervisor");
  await post(server,"enable",{ mapId:id });
  await post(server,"launch",{});
}

test("revision gap survives restart and concurrent duplicate notifications drain once", async ({ page }) => {
  const server = new LabServer(true);
  await server.start();
  try {
    await prepare(server);
    const reference = "RG-S-202";
    const delayed = await post(server,"move",{reference,code:"GO",notify:false},"partner");
    await post(server,"move",{reference,code:"SITE",notify:true},"partner");
    await page.goto(server.origin + "/#south");
    await expect(page.getByRole("region",{name:"Field visits"}).getByText(/Gap at revision 2/)).toBeVisible();
    await page.getByRole("button",{name:"Claim RG-S-202"}).click();
    await page.getByLabel("Handover for RG-S-202").fill("Waiting on the departure");
    await page.getByRole("button",{name:"Save note"}).click();
    await expect(page.getByText("Waiting on the departure",{exact:true})).toBeVisible();
    await server.stop();
    await server.start();
    await page.goto(server.origin + "/#south");
    await expect(page.getByText("Waiting on the departure",{exact:true})).toBeVisible();
    const outcomes = await Promise.all([1,2].map(() => post(server,"notify",delayed,"partner")));
    expect(outcomes.map(x => x.result).sort()).toEqual(["Applied","Duplicate"]);
    await server.stop();
    await server.start();
    expect((await post(server,"notify",delayed,"partner")).result).toBe("Duplicate");
    await page.goto(server.origin + "/#south");
    await expect(page.getByText("Ari · On site")).toBeVisible();
    const state = (await (await page.request.get(server.origin + "/api/south")).json()).state;
    expect(state.jobs[0].applied).toHaveLength(2);
  } finally { await server.stop(); }
});

test("South supervisor rejects swapped codes, binds acceptance and resumes the original jobs", async ({ page }) => {
  const server = new LabServer(true);
  const button = (name: string) => page.getByRole("button", { name, exact: true });
  await server.start();
  try {
    await page.goto(server.origin + "/#south");
    await button("Prepare rehearsal").click();
    await expect(page.getByText(/North 3\/3 · RG-S-201 manual/)).toBeVisible({ timeout: 20000 });
    await button("Test swapped codes").click();
    await expect(page.getByText(/A second technician/)).toBeVisible();
    await button("Test corrected codes").click();
    await page.getByLabel("Supervisor reason").fill("Field log matched");
    await button("Approve South").click();
    await button("Activate field pilot").click();
    await button("Confirm three visits").click();
    await expect(page.getByText("RG-S-204", { exact:true }).first()).toBeVisible({ timeout: 20000 });
    const read = async () => (await (await page.request.get(server.origin + "/api/south")).json()).state.jobs;
    const original = await read();
    expect(new Set(original.map((j: { jobId: number }) => j.jobId)).size).toBe(3);
    await server.stop();
    await server.start();
    await page.goto(server.origin + "/#south");
    await expect(page.getByText("RG-S-202", { exact:true }).first()).toBeVisible();
    expect(await read()).toEqual(original);
    expect((await page.request.post(server.origin + "/api/south/launch", { data: {} })).status()).toBe(403);
  } finally { await server.stop(); }
});
