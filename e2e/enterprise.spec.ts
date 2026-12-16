import { expect, test } from "@playwright/test";
import { LabServer } from "./backend";

test("enterprise discovery gives the partner a named blocker and keeps foreign personas out", async ({ request }) => {
  const server = new LabServer();
  try {
    await server.start(undefined, { PILOT_ENTERPRISE: "1" });
    const root = server.origin + "/api/enterprise/harbour";
    const headers = { "X-Review-Actor": "harbour-partner" };
    const response = await request.get(root, { headers });
    expect(response.status()).toBe(200);
    expect(await response.json()).toMatchObject({
      unit: "harbour", mode: "Legacy", discovery: {
        owner: "Intake lead",
        volume: 12,
        requirements: expect.arrayContaining([expect.objectContaining({ acceptance: "Cutover gate" })]),
        decisions: [expect.objectContaining({ id: "held-row-owner", critical: true, resolution: null })],
      },
    });
    const unauthorized = await request.get(root, { headers: { "X-Review-Actor": "ridge-partner" } });
    expect(unauthorized.status()).toBe(403);
  } finally {
    await server.stop();
  }
});

test("unit policy is versioned and preview changes no unit", async ({ request }) => {
  const server = new LabServer();
  try {
    await server.start(undefined, { PILOT_ENTERPRISE: "1" });
    const root = server.origin + "/api/enterprise/";
    const headers = { "X-Review-Actor": "harbour-partner" };
    const change = { revision: 1, deadlineMinutes: 40, cashReviewer: "lee", bankNeedsFee: true };
    const read = (unit: string) => request.get(root + unit, { headers: { "X-Review-Actor": unit + "-partner" } }).then(r => r.json());
    const ridge = await read("ridge");
    const plains = await read("plains");
    const preview = await request.post(root + "harbour/policy", { headers, data: { ...change, preview: true } });
    expect(preview.status()).toBe(200);
    expect(await preview.json()).toMatchObject({ revision: 2, cashReviewer: "lee", bankNeedsFee: true });
    expect((await read("harbour")).policy.revision).toBe(1);
    const applied = await request.post(root + "harbour/policy", { headers, data: change });
    expect(applied.ok()).toBeTruthy();
    expect((await read("harbour")).policy).toMatchObject({ revision: 2, deadlineMinutes: 40 });
    expect((await read("ridge")).policy).toEqual(ridge.policy);
    expect((await read("plains")).policy).toEqual(plains.policy);
    expect((await request.post(root + "harbour/policy", { headers, data: change })).status()).toBe(409);
  } finally {
    await server.stop();
  }
});
