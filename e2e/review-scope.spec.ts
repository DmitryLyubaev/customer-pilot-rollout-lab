import { expect, test } from "@playwright/test";
import { ReviewLab } from "./review-host";

test("a delayed response from the previous team cannot repaint the selected queue", async ({ page }) => {
  test.skip(process.env.REVIEW_TEST !== "1", "Start the local engagement demo dependencies");
  test.setTimeout(100_000);
  const app = new ReviewLab();
  let releaseResponse!: () => void;
  let responseCaptured!: () => void;
  const allowed = new Promise<void>(resolve => { releaseResponse = resolve; });
  const captured = new Promise<void>(resolve => { responseCaptured = resolve; });
  try {
    await app.start();
    await page.goto(app.origin + "/#review");
    await page.getByRole("button", { name: "Import spreadsheet" }).click();
    await expect(page.getByText("2 new · 0 already present", { exact: true })).toBeVisible();
    await page.getByRole("button", { name: "Open WL-042", exact: true }).click();

    const wattle = "**/review-gateway/teams/wattle";
    await page.route(wattle, async route => {
      const response = await route.fetch();
      responseCaptured();
      await allowed;
      await route.fulfill({ response });
    }, { times: 1 });
    await page.getByRole("button", { name: "Refresh review", exact: true }).click();
    await captured;
    await page.getByLabel("Review team").selectOption("banksia");
    const empty = page.getByText("No engagements match these filters.", { exact: true });
    await expect(empty).toBeVisible();

    const delivered = page.waitForResponse(response => response.url().endsWith("/review-gateway/teams/wattle"));
    releaseResponse();
    await (await delivered).finished();
    await page.evaluate(() => new Promise<void>(resolve =>
      requestAnimationFrame(() => requestAnimationFrame(() => resolve()))));
    await expect(empty).toBeVisible();
    await expect(page.getByRole("button", { name: "Open WL-042", exact: true })).toHaveCount(0);

    await page.getByLabel("Review team").selectOption("wattle");
    await expect(page.getByRole("button", { name: "Open WL-042", exact: true })).toBeVisible();
  } finally {
    releaseResponse();
    await app.stop();
  }
});
