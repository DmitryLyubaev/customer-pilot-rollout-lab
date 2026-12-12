import { test, expect } from "@playwright/test";
import { LabServer } from "./backend.js";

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
    await expect(page.getByText(/Gap/)).toBeVisible();
    await server.stop();
    await server.start();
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
