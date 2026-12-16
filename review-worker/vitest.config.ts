import { cloudflareTest } from "@cloudflare/vitest-plugin";
import { defineConfig } from "vitest/config";

export default defineConfig({
  plugins: [cloudflareTest({ wrangler: { configPath: "./review-worker/wrangler.jsonc" } })],
  test: { include: ["review-worker/*.test.ts"] },
});
