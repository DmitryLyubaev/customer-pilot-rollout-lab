import { test, expect } from "@playwright/test";
import { readFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { LabServer } from "./backend.js";

test("the embedded product release agrees with the root file and browser outside the checkout", async ({ page }) => {
  const server = new LabServer();
  await server.start(tmpdir());
  try {
    const response = await page.request.get(server.origin + "/api/version");
    expect(response.status()).toBe(200);
    const version = (await readFile("VERSION", "utf8")).trim();
    expect(version).toMatch(/^1\.0\.0\.[1-9]\d*$/);
    const index = await readFile("README.md", "utf8");
    const revisions = Array.from(index.matchAll(/^\| v1\.0\.0\.(\d+) \|/gm), match => Number(match[1]));
    const latest = Number(version.split(".").at(-1));
    expect(revisions).toEqual(Array.from({ length: latest - 5 }, (_, index) => latest - index));
    expect(await response.json()).toEqual({ version });
    await page.goto(server.origin);
    await expect(page.getByLabel("Product version")).toHaveText("v" + version);
  } finally {
    await server.stop();
  }
});
