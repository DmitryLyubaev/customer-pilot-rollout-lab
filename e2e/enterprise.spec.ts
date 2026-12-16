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

test("legacy mapping reconciles ambiguous rows and stable reimports", async ({ request }) => {
  const server = new LabServer();
  try {
    await server.start(undefined, { PILOT_ENTERPRISE: "1" });
    const root = server.origin + "/api/enterprise/harbour/";
    const headers = { "X-Review-Actor": "harbour-partner" };
    const preview = await request.post(root + "map-preview", { headers, data: {} });
    expect(preview.status()).toBe(200);
    const view = await preview.json();
    expect(view).toMatchObject({ input: 12, accepted: 10, repeated: 1 });
    expect(view.rows[0]).toMatchObject({ id: "KR-042", source: "KS-042", cents: 12000, status: "approved" });
    expect(view.holds).toEqual([expect.objectContaining({ source: "KS-052", code: "owner" })]);
    const invalid = await request.post(root + "mapping", { headers, data: {
      revision: 1, idColumn: "reference", amountColumn: "gross", datePattern: "yyyy-MM-dd",
      owners: [{ code: "TEAM", value: "Lee" }, { code: "TEAM", value: "Sam" }],
      statuses: [{ code: "OK", value: "approved" }, { code: "OPEN", value: "open" }],
    } });
    expect(invalid.status()).toBe(400);
    for (const [created, unchanged] of [[10, 0], [0, 10]]) {
      const imported = await request.post(root + "import", { headers: { "X-Review-Actor": "harbour-preparer" }, data: {} });
      expect(await imported.json()).toMatchObject({ created, unchanged });
    }
    const scoped = (unit: string) => request.get(server.origin + "/api/engagements/" + unit, {
      headers: { "X-Review-Actor": unit + "-partner" },
    }).then(response => response.json());
    expect((await scoped("harbour")).cases).toHaveLength(10);
    expect((await scoped("ridge")).cases).toHaveLength(0);
  } finally {
    await server.stop();
  }
});
