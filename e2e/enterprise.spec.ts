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

async function readyHarbour(api: ReturnType<typeof unitApi>) {
  expect((await api.post("discovery", { decision: "held-row-owner", reason: "Intake lead owns holds" })).ok()).toBeTruthy();
  expect((await api.post("source", { revision: 1, source: "KS-052", correction: "assign-owner" }, "preparer")).ok()).toBeTruthy();
  expect(await (await api.post("readiness")).json()).toMatchObject({ ready: true });
  expect(await (await api.post("parallel")).json()).toMatchObject({ reconciled: true });
}

async function reviewHttp(request: import("@playwright/test").APIRequestContext, server: LabServer, unit = "harbour") {
  const root = server.origin + "/api/engagements/" + unit;
  const fetch = async (path: string, role: string, data?: object) => {
    const headers = { "X-Review-Actor": unit + "-" + role };
    const result = data ? await request.post(root + path, { headers, data }) : await request.get(root + path, { headers });
    expect(result.ok(), await result.text()).toBeTruthy();
    return result.json();
  };
  return fetch;
}

async function signNative(request: import("@playwright/test").APIRequestContext, server: LabServer, unit = "harbour", id = "KR-042") {
  const review = await reviewHttp(request, server, unit);
  for (const [schedule, lines] of [["B", [{ id: "L01", cents: 12000 }, { id: "L02", cents: 8000 }]],
    ["F", [{ id: "F01", cents: 2500 }]]] as const)
    await review("/" + id + "/evidence", "preparer", { schedule, lines, reason: "Synthetic schedule" });
  for (const taskId of ["cash", "reconciliation", "fees"]) {
    const row = (await review("", "preparer")).cases.find((item: {id: string}) => item.id === id);
    const task = row.tasks.find((item: {id: string}) => item.id === taskId);
    const evidence = [...task.dependencies].sort().map(schedule => {
      const source = row.documents.findLast((doc: {schedule: string}) => doc.schedule === schedule);
      return { schedule, revision: source.revision, digest: source.digest };
    });
    const submitted = await review("/" + id + "/submit", "preparer", { task: taskId, version: task.version, evidence, reason: "Prepared" });
    const reviewer = submitted.assignee?.endsWith("-lee") ? "lee" : "sam";
    await review("/" + id + "/approve", reviewer, { task: taskId, version: submitted.version, evidence, reason: "Checked" });
  }
  const row = (await review("", "partner")).cases.find((item: {id: string}) => item.id === id);
  return review("/" + id + "/sign-off", "partner", { revision: row.revision, reason: "Synthetic partner accepted" });
}

test("cutover resumes after a real restart and fallback preserves receipt and new work", async ({ request }) => {
  const server = new LabServer();
  const options = { PILOT_ENTERPRISE: "1" };
  try {
    await server.start(undefined, options);
    let api = unitApi(request, server);
    expect((await api.post("cutover", { action: "begin" })).status()).toBe(409);
    await readyHarbour(api);
    const uat = await (await api.post("acceptance")).json();
    expect((await api.post("supervise", { acceptance: uat.id, reason: "Partner verified the current candidate" })).ok()).toBeTruthy();
    const begun = await api.post("cutover", { action: "begin" });
    expect(begun.status()).toBe(200);
    const checkpoint = await begun.json();
    expect(checkpoint).toMatchObject({ status: "Frozen", sourceRevision: 2 });
    await server.stop();
    await server.start(undefined, options);
    api = unitApi(request, server);
    expect(await (await api.post("cutover", { action: "resume", checkpoint: checkpoint.id })).json()).toMatchObject({ status: "Applied" });
    const signoff = await signNative(request, server);
    const review = await reviewHttp(request, server);
    const operation = crypto.randomUUID();
    const receipt = await review("/KR-042/release", "partner", { revision: signoff.revision, signOff: signoff.id, operation });
    expect((await api.post("source", { revision: 2, source: "KS-054", correction: "new-work" }, "preparer")).ok()).toBeTruthy();
    expect((await api.post("cutover", { action: "fallback", checkpoint: checkpoint.id })).ok()).toBeTruthy();
    expect(await (await api.get()).json()).toMatchObject({ mode: "Legacy", pendingReconciliation: true });
    expect(await review("/KR-042/receipt/" + operation, "partner")).toEqual(receipt);
    expect((await api.post("cutover", { action: "begin" })).status()).toBe(409);
    await api.post("readiness");
    await api.post("parallel");
    expect((await api.post("cutover", { action: "reconcile" })).ok()).toBeTruthy();
    const current = await review("", "partner");
    expect(current.cases.some((item: {id: string}) => item.id === "KR-054")).toBeTruthy();
    expect(current.cases.find((item: {id: string}) => item.id === "KR-042").receipts).toEqual([receipt]);
    expect((await (await unitApi(request, server, "ridge").get()).json()).mode).toBe("Legacy");
    expect((await (await unitApi(request, server, "plains").get()).json()).mode).toBe("Legacy");
  } finally {
    await server.stop();
  }
});

test("supervisor GO binds named acceptance to Harbour and expires when the input moves", async ({ request }) => {
  const server = new LabServer();
  try {
    await server.start(undefined, { PILOT_ENTERPRISE: "1" });
    const api = unitApi(request, server);
    await readyHarbour(api);
    expect((await api.post("cutover", { action: "begin" })).status()).toBe(409);
    const acceptance = await api.post("acceptance");
    expect(acceptance.ok()).toBeTruthy();
    const uat = await acceptance.json();
    expect(uat).toMatchObject({ passed: true, unit: "harbour" });
    const approve = await api.post("supervise", { acceptance: uat.id, reason: "Partner verified scope and source" });
    expect(approve.ok()).toBeTruthy();
    expect(await approve.json()).toMatchObject({ outcome: "GO", actor: "harbour-partner", candidate: uat.candidate });
    expect((await api.post("source", { revision: 2, source: "KS-052", correction: "update-amount" }, "preparer")).ok()).toBeTruthy();
    await api.post("readiness");
    await api.post("parallel");
    expect((await api.post("cutover", { action: "begin" })).status()).toBe(409);
    expect((await api.post("supervise", { acceptance: uat.id, reason: "Older acceptance" })).status()).toBe(409);
    expect(await (await api.get()).json()).toMatchObject({ mode: "Legacy", decision: { outcome: "HOLD" } });
    expect(await (await unitApi(request, server, "ridge").get()).json()).toMatchObject({ mode: "Legacy", decision: { outcome: "HOLD" } });
  } finally {
    await server.stop();
  }
});

async function authorize(api: ReturnType<typeof unitApi>) {
  const uat = await (await api.post("acceptance")).json();
  expect(uat.passed).toBe(true);
  expect((await api.post("supervise", { acceptance: uat.id, reason: "Review passed for this exact unit candidate" })).ok()).toBeTruthy();
}

test("cutover guard stops import during freeze and expires old release inputs", async ({ request }) => {
  const server = new LabServer();
  try {
    await server.start(undefined, { PILOT_ENTERPRISE: "1" });
    const api = unitApi(request, server);
    await readyHarbour(api);
    await authorize(api);
    const checkpoint = await (await api.post("cutover", { action: "begin" })).json();
    expect((await api.post("import", {}, "preparer")).status()).toBe(409);
    expect((await api.post("cutover", { action: "resume", checkpoint: checkpoint.id })).ok()).toBeTruthy();
    const signoff = await signNative(request, server);
    expect((await api.post("source", { revision: 2, source: "KS-042", correction: "update-amount" }, "preparer")).ok()).toBeTruthy();
    const release = await request.post(server.origin + "/api/engagements/harbour/KR-042/release", {
      headers: { "X-Review-Actor": "harbour-partner" },
      data: { revision: signoff.revision, signOff: signoff.id, operation: crypto.randomUUID() },
    });
    expect(release.status()).toBe(409);
    expect(await release.json()).toMatchObject({ code: "source_changed" });
    await api.post("cutover", { action: "fallback", checkpoint: checkpoint.id });
    expect((await api.post("import", {}, "preparer")).status()).toBe(409);
    await api.post("readiness");
    await api.post("parallel");
    expect((await api.post("cutover", { action: "reconcile" })).ok()).toBeTruthy();
    const review = await reviewHttp(request, server);
    const row = (await review("", "partner")).cases.find((item: {id: string}) => item.id === "KR-042");
    expect(row.tasks.map((task: {state: string}) => task.state)).toEqual(["Reopened", "Reopened", "Approved"]);
    expect(row.signOffs[0].id).toBe(signoff.id);
  } finally {
    await server.stop();
  }
});

test("a ready Ridge is gated and overlapping IDs stay unit-scoped", async ({request}) => {
  const server = new LabServer();
  try {
    await server.start(undefined, { PILOT_ENTERPRISE: "1" });
    const harbour = unitApi(request, server);
    const ridge = unitApi(request, server, "ridge");
    await readyHarbour(harbour);
    await harbour.post("import", {}, "preparer");
    await ridge.post("discovery", { decision: "held-row-owner", reason: "Intake lead owns holds" });
    await ridge.post("source", { revision: 1, source: "KS-042", correction: "attach-fee" }, "preparer");
    expect(await (await ridge.post("readiness")).json()).toMatchObject({ready: true});
    expect(await (await ridge.post("parallel")).json()).toMatchObject({reconciled: true});
    expect((await ridge.post("import", {}, "preparer")).ok()).toBeTruthy();
    const w = await reviewHttp(request, server);
    const r = await reviewHttp(request, server, "ridge");
    expect((await w("", "partner")).cases.some((item: {id: string}) => item.id === "KR-042")).toBeTruthy();
    expect((await r("", "partner")).cases.some((item: {id: string}) => item.id === "KR-042")).toBeTruthy();
    expect(await (await ridge.post("acceptance")).json()).toMatchObject({passed: false});
    expect((await ridge.post("cutover", {action: "begin"})).status()).toBe(409);
    expect((await request.get(server.origin + "/api/engagements/harbour/KR-042/receipt/" + crypto.randomUUID(), {
      headers: { "X-Review-Actor": "ridge-partner" },
    })).status()).toBe(403);
  } finally {
    await server.stop();
  }
});

test("a support decision binds operator and action to current scoped evidence", async ({request})=>{
  const server = new LabServer();
  try {
    await server.start(undefined, {PILOT_ENTERPRISE:"1"});
    const api=unitApi(request,server);
    expect((await api.post("import",{},"preparer")).ok()).toBeTruthy();
    const headers={"X-Review-Actor":"harbour-partner"};
    const getEvidence=()=>request.get(server.origin+"/api/enterprise/harbour/evidence/KR-042",{headers}).then(r=>r.json());
    const first=await getEvidence();
    const review=await reviewHttp(request,server);
    await review("/KR-042/evidence","preparer",{schedule:"B",lines:[{id:"L01",cents:12000}],reason:"Source attached"});
    const input={reference:"KR-042",stamp:first.stamp,action:"manual_review",decision:"Accepted",reason:"Fee evidence is still missing"};
    const declined=await api.post("remediation",input);
    expect(declined.status()).toBe(409);
    expect(await declined.json()).toMatchObject({code:"stale_support"});
    const current=await getEvidence();
    expect((await api.post("remediation",{...input,stamp:current.stamp},"preparer")).status()).toBe(403);
    const accepted=await api.post("remediation",{...input,stamp:current.stamp});
    expect(accepted.status()).toBe(200);
    expect(await accepted.json()).toMatchObject({actor:"harbour-partner",action:"manual_review",stamp:current.stamp,decision:"Accepted"});
    expect(await getEvidence()).toEqual(current);
    const firstId=(await accepted.json()).id;
    expect(await (await api.post("remediation",{...input,stamp:current.stamp})).json()).toMatchObject({id:firstId});
    expect((await api.post("remediation",{...input,stamp:current.stamp,decision:"Declined"})).ok()).toBeTruthy();
    const reversed=await api.post("remediation",{...input,stamp:current.stamp});
    expect(reversed.ok()).toBeTruthy();
    expect((await reversed.json()).id).not.toBe(firstId);
    expect(await review("/advance","partner",{minutes:10080})).toBeTruthy();
    const later=await getEvidence();
    expect(later.timeline.length).toBeGreaterThan(current.timeline.length);
    expect(later.revision).toBe(current.revision);
    expect((await api.post("remediation",{...input,stamp:current.stamp})).status()).toBe(409);
  } finally {
    await server.stop();
  }
});
