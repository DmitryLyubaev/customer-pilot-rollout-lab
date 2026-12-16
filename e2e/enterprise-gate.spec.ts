import { expect, test } from "@playwright/test";
import { mkdir, readFile, writeFile } from "node:fs/promises";
import { join } from "node:path";
import { ReviewLab } from "./review-host";

test("the partner corrects a hold and downloads a scoped Harbour cutover decision", async ({page}) => {
  test.skip(process.env.REVIEW_TEST !== "1", "Start local Worker dependencies");
  test.setTimeout(145_000);
  const app = new ReviewLab(true);
  const folder = process.env.ENTERPRISE_EVIDENCE_DIR;
  const button = (name: string) => page.getByRole("button", {name, exact: true});
  try {
    await app.start();
    await page.goto(app.origin + "/#enterprise");
    await expect(page.getByText("Legacy workflow · Simulated partner · Local environment")).toBeVisible();
    await page.getByText("Cutover readiness", {exact: true}).click();
    await button("Check readiness").click();
    await expect(page.getByRole("status").filter({hasText: /^Hold$/})).toBeVisible();
    if (folder) {
      await mkdir(folder, {recursive: true});
      await page.screenshot({path: join(folder, "cutover-hold.png"), fullPage: true});
    }
    await page.setViewportSize({width: 390, height: 820});
    await page.getByLabel("Discovery decision reason").fill("Intake lead owns every hold");
    await button("Record discovery decision").click();
    await expect(page.getByText(/Intake lead owns every hold/)).toBeVisible();
    await button("Correct source row").focus();
    await expect(button("Correct source row")).toBeFocused();
    await page.keyboard.press("Enter");
    await expect(page.getByText("Source revision 2", {exact: true})).toBeVisible();
    await button("Check readiness").click();
    await expect(page.getByText("Ready to compare", {exact: true})).toBeVisible();
    await button("Run parallel comparison").click();
    await expect(page.getByText("Rows reconciled", {exact: true})).toBeVisible();
    await button("Run supervisor UAT").click();
    await expect(page.getByText("Supervisor UAT passed", {exact: true})).toBeVisible();
    await page.getByLabel("Supervisor reason").fill("Harbour's current synthetic checks passed");
    await button("Record GO").click();
    await expect(page.getByText(/Cutover decision GO/)).toBeVisible();

    const download = page.waitForEvent("download");
    await page.getByRole("link", {name: "Download cutover decision"}).click();
    const downloaded = await download;
    const path = await downloaded.path();
    const evidence = JSON.parse(await readFile(path!, "utf8"));
    expect(evidence).toMatchObject({unit: "harbour", outcome: "GO", actor: "harbour-partner", checks: expect.any(Array)});
    if (folder) await writeFile(join(folder, "cutover-go.json"), JSON.stringify(evidence, null, 2) + "\n");
    await button("Save cutover checkpoint").click();
    await expect(page.getByText(/Checkpoint Frozen/)).toBeVisible();
    await app.stop();
    await app.start();
    await page.goto(app.origin + "/#enterprise");
    await page.getByText("Cutover readiness", {exact: true}).click();
    await button("Resume cutover").click();
    await expect(page.getByText("Pilot workflow · Simulated partner · Local environment")).toBeVisible();
    if (folder) await page.screenshot({path: join(folder, "cutover-pilot.png"), fullPage: true});
    await page.getByLabel("Business unit").selectOption("plains");
    await expect(page.getByText("Legacy workflow · Simulated partner · Local environment")).toBeVisible();
    await page.getByLabel("Business unit").selectOption("ridge");
    await expect(page.getByText("Legacy workflow · Simulated partner · Local environment")).toBeVisible();
  } finally {
    await app.stop();
  }
});
