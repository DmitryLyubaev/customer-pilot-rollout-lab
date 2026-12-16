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
