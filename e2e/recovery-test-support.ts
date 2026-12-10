import { expect, type APIRequestContext } from "@playwright/test";
import type { LabServer } from "./backend.js";

export async function enableRecovery(request: APIRequestContext, server: LabServer) {
  const path = `${server.origin}/api/recovery/juniper/pilot`;
  const headers = { "X-Pilot-Role": "operator" };
  const uat = await request.post(`${path}/uat`, { headers, data: {} });
  expect(uat.ok()).toBeTruthy();
  const { latestRun } = await uat.json();
  expect(latestRun.passed).toBe(true);

  const activation = await request.post(`${path}/activate`, { headers, data: { uatRunId: latestRun.id } });
  expect(activation.ok()).toBeTruthy();
  expect(await activation.json()).toMatchObject({ state: "Active", activeUatRunId: latestRun.id });
}
