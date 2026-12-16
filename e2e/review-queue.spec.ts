import { expect, test } from "@playwright/test";
import { ReviewLab } from "./review-host";

test("engagement dry run and import reconcile and reopening the queue retains filters", async ({ page }) => {
  test.skip(process.env.REVIEW_TEST!=="1","Start the local review demo dependencies");
  test.setTimeout(100_000);
  const app=new ReviewLab();
  try {
    await app.start();
    await page.goto(app.origin+"/#review");
    await page.getByRole("button",{name:"Dry-run spreadsheet"}).click();
    await expect(page.getByText("3 rows · 2 accepted · 1 held",{exact:true})).toBeVisible();
    await expect(page.getByText("No engagements match these filters.",{exact:true})).toBeVisible();
    await page.getByRole("button",{name:"Import spreadsheet"}).click();
    await expect(page.getByText("2 new · 0 already present",{exact:true})).toBeVisible();
    await page.getByRole("button",{name:"Import spreadsheet"}).click();
    await expect(page.getByText("0 new · 2 already present",{exact:true})).toBeVisible();
    await page.getByLabel("Filter by owner").fill("Wattle preparer");
    await page.getByLabel("Filter by blocker").selectOption("open");
    await page.getByRole("button",{name:"Open WL-042"}).click();
    await expect(page.getByRole("heading",{name:"WL-042"})).toBeVisible();
    await expect(page.getByRole("heading",{name:"Cash review"})).toBeVisible();
    await page.getByRole("button",{name:"Back to queue"}).click();
    await expect(page.getByLabel("Filter by owner")).toHaveValue("Wattle preparer");
    await expect(page.getByLabel("Filter by blocker")).toHaveValue("open");
  } finally { await app.stop(); }
});
