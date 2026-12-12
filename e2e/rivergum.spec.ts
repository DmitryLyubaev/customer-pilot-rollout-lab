import { test as base, expect, type APIRequestContext } from "@playwright/test";
import { LabServer } from "./backend.js";

const test = base.extend<{ server: LabServer }>({
  server: async ({}, use) => {
    const server = new LabServer();
    await server.start();
    try {
      await use(server);
    } finally {
      await server.stop();
    }
  },
});

const operator = { "X-Pilot-Role": "operator" };
const supervisor = { "X-Pilot-Role": "supervisor" };
const partner = { "X-Pilot-Role": "partner" };
const mapping = "depot,route,zone\nNorth,BNE-N,Australia/Brisbane\nSouth,BNE-S,Australia/Brisbane";

function api(server: LabServer, request: APIRequestContext) {
  return async (path: string, data?: object, headers = operator, expected = 200) => {
    const url = server.origin + "/api/rivergum/" + path;
    const response = data === undefined ? await request.get(url) : await request.post(url, { headers, data });
    expect(response.status(), path + " " + (await response.text()).slice(0, 160)).toBe(expected);
    return (await response.body()).length ? response.json() : null;
  };
}

test("depot CSV rejects all bad rows and keeps both depots manual across restart", async ({ server, request, page }) => {
  const call = api(server, request);
  const draft = await call("draft", { csv: mapping });
  expect(draft.rows.map((row: { depot: string }) => row.depot)).toEqual(["North", "South"]);
  const csv = "depot,route,zone\nNorth,,Bad/Zone\nNorth,BNE-S,Australia/Brisbane";
  const invalid = await call("draft", { csv }, operator, 400);
  expect(invalid.errors.join(" ")).toMatch(/line 2.*route.*line 2.*zone.*line 3.*duplicate/i);
  await server.stop();
  await server.start();
  expect(await call("draft")).toEqual(draft);
  await page.goto(server.origin + "/#dispatch");
  await expect(page.getByText("Manual", { exact: true })).toHaveCount(2);
  expect((await (await request.get(server.origin + "/api/rollout")).json()).accounts).toHaveLength(2);
});

test("preflight verifies capabilities and routes over HTTP with zero job requests", async ({ server, request }) => {
  const call = api(server, request);
  const draft = await call("draft", { csv: mapping });
  for (const fault of ["MissingRoute", "Incompatible", "NoLookup", "Offline", "Absent", "DelaySouth", "StopBeforeSave"]) {
    await call("fixture", { fault }, partner);
    const check = await call("preflight", { draftId: draft.id });
    expect(check.passed).toBe(false);
    expect(check.action.length).toBeGreaterThan(5);
  }
  await call("fixture", { fault: "Ready" }, partner);
  expect(await call("preflight", { draftId: draft.id })).toMatchObject({ passed: true, contract: "dispatch-1" });
  expect(await call("checks")).toMatchObject({ passed: true });
  await call("draft", { csv: mapping });
  expect(await call("checks")).toMatchObject({ passed: false });
  expect(await call("counts")).toMatchObject({ creates: 0, jobs: 0 });
});

type Call = ReturnType<typeof api>;
async function prepare(call: Call, csv = mapping) {
  const draft = await call("draft", { csv });
  const check = await call("preflight", { draftId: draft.id });
  expect(check.passed).toBe(true);
  return call("preview");
}

test("preview exposes the summer hour and an incorrect route without sending", async ({ server, request }) => {
  const call = api(server, request);
  const wrong = await prepare(call, mapping.replace("Brisbane", "Sydney"));
  expect(wrong.passed).toBe(false);
  expect(wrong.rows[0]).toMatchObject({ expected: { visit: "2026-12-08 13:00" }, actual: { visit: "2026-12-08 14:00" } });
  expect(wrong.rows[1].actual.visit).toBe("2026-07-08 13:00");
  const route = await prepare(call, mapping.replace("BNE-N", "BNE-S"));
  expect(route.rows[0].differences).toEqual(["route"]);
  expect((await prepare(call)).passed).toBe(true);
  expect(await call("counts")).toMatchObject({ creates: 0, jobs: 0 });
});

async function decide(call: Call, evidence: string, depot = "North") {
  return call("decision", { evidence, depot, approved: true, reason: "Route and visit time checked" }, supervisor);
}

async function launch(call: Call) {
  const decision = await decide(call, (await prepare(call)).evidence);
  return call("activate", { decisionId: decision.id, depot: "North" });
}

test("supervisor sign-off binds exact evidence and depot to operator activation", async ({ server, request }) => {
  const call = api(server, request);
  const wrong = await prepare(call, mapping.replace("Brisbane", "Sydney"));
  const input = { evidence: wrong.evidence, depot: "North", approved: true, reason: "Checked" };
  await call("decision", input, supervisor, 409);
  await call("decision", input, operator, 403);
  const original = await decide(call, (await prepare(call)).evidence);
  const activate = { decisionId: original.id, depot: "North" };
  await call("activate", activate, supervisor, 403);
  await call("activate", { ...activate, depot: "South" }, operator, 409);
  await call("fixture", { fault: "Offline" }, partner);
  await call("activate", activate, operator, 409);
  await call("fixture", { fault: "Ready" }, partner);
  await prepare(call);
  await call("activate", activate, operator, 409);
  await launch(call);
  expect((await call("pilot")).active).toEqual(["North"]);
  const next = await call("draft", { csv: mapping.replace("Brisbane", "Sydney") });
  expect((await call("pilot")).activeDrafts.North).toBeLessThan(next.id);
  expect((await call("counts")).creates).toBe(0);
});

async function confirm(server: LabServer, request: APIRequestContext, ref: string, event = ref) {
  const result = await request.post(server.origin + "/api/partner/callback", {
    data: { accountId: "rivergum", bookingReference: ref, partnerEventId: event, status: "CONFIRMED" },
  });
  expect(result.status()).toBe(202);
  return result.json();
}

async function dispatch(call: Call, ref: string, state: string) {
  let item;
  await expect.poll(async () => {
    item = (await call("bookings")).find((row: { reference: string }) => row.reference === ref);
    return item?.state;
  }, { timeout: 10000 }).toBe(state);
  return item!;
}

test("one manual refresh reads bookings once and displays the completed visit", async ({ server, request, page }) => {
  const reference = "RG-S-201";
  const refresh = page.getByRole("button", { name: "Refresh bookings" });
  const row = page.getByRole("row", { name: reference });
  await page.goto(server.origin + "/#dispatch");
  // Finish the initial load before measuring requests from the manual refresh.
  await expect(refresh).toBeEnabled({ timeout: 30_000 });
  await expect(row).toContainText("Pending");
  await confirm(server, request, reference);
  await dispatch(api(server, request), reference, "Manual");

  let reads = 0;
  page.on("request", req => {
    if (req.url() === server.origin + "/api/rivergum/bookings" && req.method() === "GET") reads++;
  });
  const history = page.waitForResponse(server.origin + "/api/rivergum/history");
  await refresh.click();
  await history;
  await expect(row).toContainText("Manual");
  await expect(refresh).toBeEnabled();
  expect(reads).toBe(1);
});

test("concurrent confirmations create one job and keep earlier and South bookings manual", async ({ server, request }) => {
  const call = api(server, request);
  await confirm(server, request, "RG-N-100");
  await dispatch(call, "RG-N-100", "Manual");
  await launch(call);
  const ref = "RG-N-101";
  const receipts = await Promise.all([confirm(server, request, ref), confirm(server, request, ref),
    confirm(server, request, ref, "N-101-again")]);
  expect(receipts.filter(item => item.duplicate)).toHaveLength(1);
  await confirm(server, request, "RG-S-201");
  await dispatch(call, "RG-S-201", "Manual");
  expect(await dispatch(call, ref, "Linked")).toMatchObject({ jobId: 1, attempts: 1 });
  const support = await request.get(server.origin + "/api/support/rivergum/" + ref);
  expect((await support.json()).confirmationCount).toBe(1);
  expect(await call("counts")).toMatchObject({ creates: 1, jobs: 1 });
});

test("lost reply survives restart and unavailable lookup without another send", async ({ server, request }) => {
  const call = api(server, request);
  await launch(call);
  const reference = "RG-N-102";
  await confirm(server, request, reference);
  await dispatch(call, reference, "Checking");
  await expect.poll(async () => (await call("counts")).jobs).toBe(1);
  const original = (await call("book")).jobs[0];
  await server.stop();
  await server.start();
  await call("fixture", { fault: "Offline" }, partner);
  await call("lookup", { reference }, operator, 409);
  await dispatch(call, reference, "Checking");
  await call("fixture", { fault: "Ready" }, partner);
  await call("lookup", { reference });
  expect((await dispatch(call, reference, "Linked")).jobId).toBe(original.id);
  expect(await call("counts")).toEqual({ jobs: 1, creates: 1, lookups: 2 });
});

test("crash after remote commit and bounded retry only after definite absence", async ({ server, request }) => {
  const call = api(server, request);
  await launch(call);
  await call("fixture", { fault: "StopBeforeSave" }, partner);
  await confirm(server, request, "RG-N-101");
  await expect.poll(async () => (await call("counts")).jobs).toBe(1);
  await server.stop();
  await server.start();
  await call("lookup", { reference: "RG-N-101" });
  await dispatch(call, "RG-N-101", "Linked");
  await call("fixture", { fault: "Absent" }, partner);
  await confirm(server, request, "RG-N-102");
  await dispatch(call, "RG-N-102", "Checking");
  await call("lookup", { reference: "RG-N-102" });
  expect((await dispatch(call, "RG-N-102", "Checking")).attempts).toBe(2);
  await call("lookup", { reference: "RG-N-102" });
  await dispatch(call, "RG-N-102", "Review");
  expect((await call("counts")).creates).toBe(3);
});

test("warning opens once at five minutes and closes on recovery", async ({ server, request }) => {
  const call = api(server, request);
  await launch(call);
  const reference = "RG-N-102";
  await confirm(server, request, reference);
  await dispatch(call, reference, "Checking");
  await expect.poll(async () => (await call("counts")).jobs).toBe(1);
  const before = await call("observe", { seconds: 299 });
  expect(before).toMatchObject({ oldest: { reference, depot: "North", seconds: 299 }, open: 0 });
  await server.stop();
  await server.start();
  expect(await call("observe", { seconds: 1 })).toMatchObject({ open: 1, total: 1 });
  expect(await call("observe", { seconds: 0 })).toMatchObject({ open: 1, total: 1 });
  await call("lookup", { reference });
  expect(await call("alerts")).toMatchObject({ open: 0, total: 1, oldest: null });
});

test("conflicting route needs fresh matching evidence and one operator decision", async ({ server, request }) => {
  const call = api(server, request);
  await launch(call);
  const reference = "RG-N-103";
  await confirm(server, request, reference);
  await dispatch(call, reference, "Conflict");
  const mismatch = await call("inspect", { reference });
  expect(mismatch.observed.fields.route).toBe("BNE-S");
  expect(mismatch.expected.route).toBe("BNE-N");
  const input = { reference, evidence: mismatch.evidence, reason: "Confirmed route with depot" };
  await call("resolve", input, operator, 409);
  await call("correct", { reference }, operator, 403);
  await call("correct", { reference }, partner);
  await call("resolve", input, operator, 409);
  const refreshed = await call("inspect", { reference });
  expect(refreshed.observed.id).toBe(mismatch.observed.id);
  const signed = { ...input, evidence: refreshed.evidence };
  await call("resolve", { ...signed, reason: " " }, operator, 409);
  const decisions = await Promise.all([0, 1].map(() => request.post(server.origin + "/api/rivergum/resolve",
    { headers: operator, data: signed })));
  expect(decisions.map(result => result.status()).sort()).toEqual([200, 409]);
  await call("resolve", signed, operator, 409);
  expect((await dispatch(call, reference, "Linked")).jobId).toBe(mismatch.observed.id);
  expect((await call("history")).filter((item: { action: string }) => item.action === "Linked")).toHaveLength(1);
});

async function northIncident(server: LabServer, request: APIRequestContext, call: Call) {
  await launch(call);
  await confirm(server, request, "RG-N-101");
  await dispatch(call, "RG-N-101", "Linked");
  await confirm(server, request, "RG-N-102");
  await dispatch(call, "RG-N-102", "Checking");
  await expect.poll(async () => (await call("counts")).jobs).toBe(2);
  await call("lookup", { reference: "RG-N-102" });
  await confirm(server, request, "RG-N-103");
  await dispatch(call, "RG-N-103", "Conflict");
}

async function resolveNorth(call: Call) {
  const reference = "RG-N-103";
  await call("correct", { reference }, partner);
  const check = await call("inspect", { reference });
  await call("resolve", { reference, evidence: check.evidence, reason: "Verified North route" });
}

test("South needs a fresh North gate and separate approval, pause holds unsent work", async ({ server, request }) => {
  const call = api(server, request);
  await northIncident(server, request, call);
  const before = await call("gate");
  expect(before).toMatchObject({ matched: 2, expected: 3, conflicts: 1, eligible: false });
  const evidence = (await call("preview")).evidence;
  await call("decision", { depot: "South", evidence, approved: true, reason: "Checked" }, supervisor, 409);
  await resolveNorth(call);
  expect(await call("gate")).toMatchObject({ matched: 3, expected: 3, eligible: true });
  expect((await call("pilot")).active).toEqual(["North"]);
  const decision = await decide(call, evidence, "South");
  const activate = { depot: "South", decisionId: decision.id };
  await call("activate", activate);
  await call("fixture", { fault: "DelaySouth" }, partner);
  await confirm(server, request, "RG-S-201");
  await dispatch(call, "RG-S-201", "Queued");
  await call("pause", { depot: "South" });
  await dispatch(call, "RG-S-201", "Held");
  await confirm(server, request, "RG-N-100");
  await dispatch(call, "RG-N-100", "Linked");
  await call("fixture", { fault: "Ready" }, partner);
  await call("activate", activate, operator, 409);
  const accepted = await decide(call, (await prepare(call)).evidence, "South");
  await call("activate", { depot: "South", decisionId: accepted.id });
  await server.stop();
  await server.start();
  await dispatch(call, "RG-S-201", "Held");
  expect((await call("counts")).jobs).toBe(4);
});

test("report is read only and an incomplete partner read blocks expansion", async ({ server, request }) => {
  const call = api(server, request);
  await northIncident(server, request, call);
  await resolveNorth(call);
  const before = await call("counts");
  const snapshot = await call("report");
  expect(snapshot).toMatchObject({ matched: 3, expected: 3, distinctJobs: 3, duplicates: 0,
    complete: true, exceptions: 0, southActive: false });
  expect(await call("report")).toEqual(snapshot);
  expect((await call("counts"))).toEqual(before);
  await call("fixture", { fault: "Offline" }, partner);
  expect(await call("report")).toMatchObject({ complete: false, eligible: false });
  expect((await call("gate")).eligible).toBe(false);
});
