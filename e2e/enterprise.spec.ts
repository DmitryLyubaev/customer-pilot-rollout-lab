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

function unitApi(request: import("@playwright/test").APIRequestContext, server: LabServer, unit = "harbour") {
  const root = server.origin + "/api/enterprise/" + unit;
  return {
    get: () => request.get(root, { headers: { "X-Review-Actor": unit + "-partner" } }),
    post: (action: string, data: object = {}, role = "partner") => request.post(root + "/" + action, {
      headers: { "X-Review-Actor": unit + "-" + role }, data,
    }),
  };
}

test("readiness blocks critical decisions and expires after a source change", async ({ request }) => {
  const server = new LabServer();
  try {
    await server.start(undefined, { PILOT_ENTERPRISE: "1" });
    const api = unitApi(request, server);
    const blocked = await api.post("readiness");
    expect(blocked.status()).toBe(200);
    expect(await blocked.json()).toMatchObject({ ready: false, issues: expect.arrayContaining([
      expect.objectContaining({ code: "discovery" }), expect.objectContaining({ code: "owner", source: "KS-052" }),
    ]) });
    expect((await api.post("discovery", { decision: "held-row-owner", reason: "Intake lead reviews held rows" })).ok()).toBeTruthy();
    expect((await api.post("source", { revision: 1, source: "KS-052", correction: "assign-owner" }, "preparer")).ok()).toBeTruthy();
    expect(await (await api.post("readiness")).json()).toMatchObject({ ready: true });
    expect((await api.post("source", { revision: 2, source: "KS-052", correction: "update-amount" }, "preparer")).ok()).toBeTruthy();
    expect(await (await api.get()).json()).toMatchObject({ readiness: { ready: true }, readinessCurrent: false });
    const ridge = unitApi(request, server, "ridge");
    expect(await (await ridge.post("readiness")).json()).toMatchObject({ ready: false, issues: expect.arrayContaining([
      expect.objectContaining({ code: "dependency", source: "KS-042" }),
    ]) });
  } finally {
    await server.stop();
  }
});

test("parallel operation finds the equal-total swap without changing receipts", async ({ request }) => {
  const server = new LabServer();
  try {
    await server.start(undefined, { PILOT_ENTERPRISE: "1" });
    const api = unitApi(request, server);
    const initial = await (await api.get()).json();
    const edit = await api.post("mapping", { ...initial.mapping, amountColumn: "forecast" });
    expect(edit.ok()).toBeTruthy();
    const response = await api.post("parallel");
    expect(response.status()).toBe(200);
    const shadow = await response.json();
    expect(shadow.legacyCents).toBe(shadow.candidateCents);
    expect(shadow.rows.filter((row: {kind: string}) => row.kind === "amount")).toEqual([
      expect.objectContaining({ source: "KS-042", legacyCents: 12000, candidateCents: 10000 }),
      expect.objectContaining({ source: "KS-043", legacyCents: 8000, candidateCents: 10000 }),
    ]);
    expect(shadow.rows).toEqual(expect.arrayContaining([
      expect.objectContaining({ source: "KS-052", kind: "missing" }),
      expect.objectContaining({ source: "KS-042", kind: "duplicate" }),
    ]));
    const cases = await request.get(server.origin + "/api/engagements/harbour", {
      headers: { "X-Review-Actor": "harbour-partner" },
    });
    expect((await cases.json()).cases).toEqual([]);
  } finally {
    await server.stop();
  }
});
