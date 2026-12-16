import { expect, it } from "vitest";
import app from "./index";

it("keeps release blocked when the local upstream is unavailable", async () => {
  const response = await app.request("/version", {}, { REVIEW_API: "http://127.0.0.1:1" });
  expect(response.status).toBe(503);
  expect(await response.json()).toMatchObject({ code: "upstream_unavailable", releaseBlocked: true });
});
