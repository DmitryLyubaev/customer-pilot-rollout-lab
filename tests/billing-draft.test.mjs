import assert from "node:assert/strict";
import { test } from "node:test";
import { draftReply, baselineReply } from "../web/src/billing-draft.ts";

export const labelledCases = [
  { visit:"FIN-101", outcome:"Unknown", operation:"demo-1", expected:/status is unknown.*look up.*demo-1/i },
  { visit:"FIN-102", outcome:"Verified", invoiceId:"INV-synthetic", expected:/receipt INV-synthetic.*matches.*approved/i },
  { visit:"FIN-103", outcome:"Excluded", expected:/warranty.*excluded/i },
  { visit:"FIN-104", outcome:"No intent", expected:/no issue intent.*compare.*approved/i },
];

for (const fixture of labelledCases) test("Draft reports " + fixture.outcome, () => {
  assert.match(draftReply(fixture), fixture.expected);
  assert.doesNotMatch(draftReply(fixture), /paid|refund|cancelled|will resend/i);
  assert.doesNotMatch(baselineReply(fixture), fixture.expected);
});
