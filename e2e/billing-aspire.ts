import { expect } from "@playwright/test";
import type { Span } from "./south-aspire";

type Dashboard = { data?: { resourceSpans?: { scopeSpans?: { spans?: Span[] }[] }[] } };

export async function billingCheckpoint(operation: string, stage: "issued" | "recovered") {
  let result: object | undefined;
  await expect.poll(async () => {
    const response = await fetch("http://127.0.0.1:18888/api/telemetry/traces?limit=1000");
    if (!response.ok) return false;
    const dashboard: Dashboard = await response.json();
    const spans = (dashboard.data?.resourceSpans ?? []).flatMap(resource =>
      (resource.scopeSpans ?? []).flatMap(scope => scope.spans ?? []))
      .filter(span => span.attributes?.some(a => a.key === "billing.operation" && a.value.stringValue === operation));
    const one = (name: string) => {
      const matching = spans.filter(span => span.name === name);
      return matching.length === 1 ? matching[0] : undefined;
    };
    const issue = one("billing.invoice.issue");
    const commit = one("billing.partner.issue");
    if (!issue || issue.status?.code !== 2 || !commit || commit.traceId !== issue.traceId || commit.parentSpanId !== issue.spanId ||
      !commit.attributes?.some(a => a.key === "billing.outcome" && a.value.stringValue === "Committed")) return false;
    const lookup = one("billing.invoice.lookup");
    const receiver = one("billing.partner.lookup");
    const recovered = one("billing.invoice.recovered");
    if (stage === "recovered" && (!lookup || lookup.traceId === issue.traceId ||
        !lookup.links?.some(link => link.traceId === issue.traceId && link.spanId === issue.spanId) ||
        receiver?.traceId !== lookup.traceId || receiver?.parentSpanId !== lookup.spanId ||
        recovered?.traceId !== lookup.traceId || recovered?.parentSpanId !== lookup.spanId)) return false;
    result = {
      operation, issueStatus: issue.status.code,
      spans: spans.map(({ name, traceId, spanId, parentSpanId, links }) => ({ name, traceId, spanId, parentSpanId, links })),
      partnerOutcome: "Committed",
    };
    return true;
  }, { timeout: 16000, message: "Aspire records the matched billing operation " + stage }).toBe(true);
  return result;
}
