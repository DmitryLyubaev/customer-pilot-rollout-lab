import { test, expect } from "@playwright/test";
import { mkdir, readFile } from "node:fs/promises";
import { execFileSync } from "node:child_process";
import { LabServer } from "./backend.js";
import { hasCheckpoint } from "./south-aspire.js";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";

async function waitForAspire(operation: string, stage: "sent" | "recovered") {
  await expect.poll(async () => {
    const response = await fetch("http://127.0.0.1:18888/api/telemetry/traces?limit=1000");
    return response.ok && hasCheckpoint(await response.json(),operation,stage);
  }, { timeout:20_000, message:"Verify RG-S-204 in Aspire at stage " + stage }).toBe(true);
}

test("South shift from silent departure to supervised handover", async ({ page }) => {
  test.setTimeout(120_000);
  const server = new LabServer(true);
  const button = (name: string) => page.getByRole("button",{ name,exact:true });
  const tile = (ref:string) => page.getByRole("article").filter({has:page.getByRole("heading",{name:ref,exact:true})});
  const download = async (name:string, file:string) => {
    const ready = page.waitForEvent("download");
    await page.getByText(name,{exact:true}).click();
    const item = await ready;
    if (process.env.SOUTH_EXPORT_DIR) {
      await mkdir(process.env.SOUTH_EXPORT_DIR,{ recursive:true });
      await item.saveAs(process.env.SOUTH_EXPORT_DIR + "/" + file);
    }
    return await item.path();
  };
  const change = async (ref:string) => {
    const card = tile(ref);
    await card.getByText("Review assignment").click();
    await card.getByLabel("Reason for change").fill("Shift relief");
    await card.getByText("Preview change").click();
    await card.getByText("Approve exact change").click();
    if (ref === "RG-S-203") {
      await card.getByText("Simulate technician").click();
      await card.getByText("Depart without notification").click();
    }
    await card.getByText("Send approved change").click();
  };
  const read = async (path:string) => {
    const response = await page.request.get(server.origin + "/api/" + path);
    expect(response.ok(),path).toBe(true);
    return response.json();
  };
  const controls = () => Promise.all(["rollout","support/juniper/JUN-201","support/cedar/CED-204"].map(read));
  await server.start();
  try {
    const original = await controls();
    await page.goto(server.origin + "/#south");
    await button("Prepare rehearsal").click();
    const manual = async () => (await read("rivergum/bookings")).find((r:{ reference:string }) => r.reference === "RG-S-201");
    await expect.poll(manual,{timeout:20_000}).toMatchObject({booking:"Confirmed",state:"Manual",jobId:null});
    const untouched = await manual();
    await button("Test swapped codes").click();
    await expect(page.getByText(/A second technician/)).toBeVisible();
    await button("Test corrected codes").click();
    await page.getByLabel("Supervisor reason").fill("Verified the supervisor log");
    await button("Approve South").click();
    await button("Activate field pilot").click();
    await button("Confirm three visits").click();
    const first = tile("RG-S-202");
    await first.getByText("Simulate technician").click();
    await first.getByText("Depart without notification").click();
    await button("Advance 599s").click();
    await expect(page.getByText("Support queue · 0 open")).toBeVisible();
    await button("Advance 1s").click();
    await expect(first).toContainText("Ari · Assigned");
    await expect(first).toContainText("Missing update");
    await button("Recover history").click();
    await expect(first).toContainText("Ari · En route");
    await change("RG-S-203");
    await expect(tile("RG-S-203")).toContainText("Refused");
    await expect(tile("RG-S-203")).toContainText("Bea · En route");
    const support = new Client({name:"shift-review",version:"1.0.0"});
    try {
      await support.connect(new StdioClientTransport({command:process.execPath,
        args:["mcp/server.ts",new URL(server.origin).port]}));
      const answer = await support.callTool({name:"explain_assignment_block",arguments:{reference:"RG-S-203"}});
      expect(JSON.stringify(answer.content)).toContain("Refused · Bea · En route");
    } finally { await support.close(); }
    await change("RG-S-204");
    await expect(button("Look up change")).toBeEnabled();
    await button("Compare shift").click();
    await expect(page.getByRole("heading",{name:"Hold for review"})).toBeVisible();
    const before = JSON.parse(await readFile(await download("Download shift","before.json"),"utf8"));
    expect(before.clear).toBe(false);
    expect(before.exceptions).toBe(1);
    expect(before.handover).toContain("1 exception.");
    expect(before.handover).toContain("1 history repair.");
    const operation = before.rows.find((r:{reference:string}) => r.reference === "RG-S-204").operation;
    expect(operation).toBeTruthy();
    const instrumented = process.env.SOUTH_VERIFY_ASPIRE === "1";
    if (instrumented) await waitForAspire(operation,"sent");
    await server.stop();
    await server.start();
    await page.goto(server.origin + "/#south");
    await button("Look up change").click();
    await expect(tile("RG-S-204")).toContainText("Dee · Assigned");
    if (instrumented) await waitForAspire(operation,"recovered");
    await page.getByText("RG-S-204 evidence timeline").click();
    const bundle = await download("Export case RG-S-204","case.json");
    expect(execFileSync(process.execPath,["scripts/check-case.mjs",bundle],{encoding:"utf8"})).toContain("Verified");
    await button("Compare shift").click();
    await expect(page.getByRole("heading",{name:"Ready for supervisor review"})).toBeVisible();
    const after = JSON.parse(await readFile(await download("Download shift","after.json"),"utf8"));
    expect(after).toMatchObject({ expected:3, distinctJobs:3, duplicates:0, exceptions:0, clear:true,
      recovered:1, refused:1, applied:1 });
    expect(after.rows.map((r:{ jobId:number })=>r.jobId)).toEqual(before.rows.map((r:{ jobId:number })=>r.jobId));
    expect(after.rows.find((r:{reference:string}) => r.reference === "RG-S-204").operation).toBe(operation);
    await page.getByLabel("Shift decision reason").fill("Confirmed all three original jobs");
    await button("Continue South").click();
    await expect(page.getByText(/Confirmed all three original jobs/)).toBeVisible();
    await page.getByLabel("Shift decision reason").fill("Awaiting supervisor");
    await button("Hold changes").click();
    await expect(page.getByText("South · Hold",{exact:true})).toBeVisible();
    await page.getByLabel("Shift decision reason").fill("Rehearse manual control");
    await button("Roll back to supervised").click();
    await expect(page.getByText("South · Supervised",{exact:true})).toBeVisible();
    await button("Compare shift").click();
    await expect(page.getByText(/North 3\/3 · RG-S-201 manual/)).toBeVisible();
    await expect(page.getByRole("heading",{name:"Ready for supervisor review"})).toBeVisible();
    expect(await controls()).toEqual(original);
    expect(await manual()).toEqual(untouched);
    const final = await read("south");
    expect(final.state.decisions[0].evidence).toEqual(after.id);
    expect(final.state.decisions.map((d:{mode:string}) => d.mode)).toEqual(["Pilot","Hold","Supervised"]);
    expect(final.north).toMatchObject({eligible:true,matched:3,expected:3});
  } finally { await server.stop(); }
});
