import { test, expect } from "@playwright/test";
import { LabServer } from "./backend.js";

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
