export type Span = {
  name: string;
  traceId: string;
  spanId: string;
  parentSpanId?: string;
  attributes?: { key: string; value: { stringValue?: string } }[];
  status?: { code?: number };
  links?: { traceId: string; spanId: string }[];
};

type Dashboard = {
  data?: { resourceSpans?: { scopeSpans?: { spans?: Span[] }[] }[] };
};

function attribute(span: Span, key: string) {
  return span.attributes?.find(item => item.key === key)?.value.stringValue;
}

export function hasCheckpoint(dashboard: Dashboard, operation: string, stage: "sent" | "recovered") {
  if (!operation) return false;
  const spans = (dashboard.data?.resourceSpans ?? [])
    .flatMap(resource => resource.scopeSpans ?? [])
    .flatMap(scope => scope.spans ?? [])
    .filter(span => attribute(span, "south.operation") === operation);

  function unique(name: string) {
    const matches = spans.filter(span => span.name === name);
    return matches.length === 1 ? matches[0] : undefined;
  }

  const send = unique("south.assignment.send");
  const decision = unique("south.partner.decision");
  if (!send?.traceId || !send.spanId || send.status?.code !== 2 || attribute(send, "south.visit") !== "RG-S-204" ||
      decision?.traceId !== send.traceId || attribute(decision, "south.outcome") !== "Applied") return false;
  if (stage === "sent") return true;

  const lookup = unique("south.assignment.lookup");
  const recovery = unique("south.assignment.recovered");
  if (!lookup?.traceId || !lookup.spanId || lookup.traceId === send.traceId ||
      attribute(lookup, "south.visit") !== "RG-S-204") return false;
  return lookup.links?.some(link => link.traceId === send.traceId && link.spanId === send.spanId) === true &&
    recovery?.traceId === lookup.traceId && recovery.parentSpanId === lookup.spanId;
}
