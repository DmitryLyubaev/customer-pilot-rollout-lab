import { expect } from '@playwright/test';

export function unitApi(request: import("@playwright/test").APIRequestContext, server: {origin:string}, unit = "harbour") {
  const root = server.origin + "/api/enterprise/" + unit;
  return {
    get: () => request.get(root, { headers: { "X-Review-Actor": unit + "-partner" } }),
    post: (action: string, data: object = {}, role = "partner") => request.post(root + "/" + action, {
      headers: { "X-Review-Actor": unit + "-" + role }, data,
    }),
  };
}

export async function readyHarbour(api: ReturnType<typeof unitApi>) {
  expect((await api.post("discovery", { decision: "held-row-owner", reason: "Intake lead owns holds" })).ok()).toBeTruthy();
  expect((await api.post("source", { revision: 1, source: "KS-052", correction: "assign-owner" }, "preparer")).ok()).toBeTruthy();
  expect(await (await api.post("readiness")).json()).toMatchObject({ ready: true });
  expect(await (await api.post("parallel")).json()).toMatchObject({ reconciled: true });
}

export async function reviewHttp(request: import("@playwright/test").APIRequestContext, server: {origin:string}, unit = "harbour") {
  const root = server.origin + "/api/engagements/" + unit;
  const fetch = async (path: string, role: string, data?: object) => {
    const headers = { "X-Review-Actor": unit + "-" + role };
    const result = data ? await request.post(root + path, { headers, data }) : await request.get(root + path, { headers });
    expect(result.ok(), await result.text()).toBeTruthy();
    return result.json();
  };
  return fetch;
}

export async function signNative(request: import("@playwright/test").APIRequestContext, server: {origin:string}, unit = "harbour", id = "KR-042", firstCents = 12000) {
  const review = await reviewHttp(request, server, unit);
  for (const [schedule, lines] of [["B", [{ id: "L01", cents: firstCents }, { id: "L02", cents: 20000-firstCents }]],
    ["F", [{ id: "F01", cents: 2500 }]]] as const)
    await review("/" + id + "/evidence", "preparer", { schedule, lines, reason: "Synthetic schedule" });
  for (const taskId of ["cash", "reconciliation", "fees"]) {
    const row = (await review("", "preparer")).cases.find((item: {id: string}) => item.id === id);
    const task = row.tasks.find((item: {id: string}) => item.id === taskId);
    if (task.state==="Approved") continue;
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
