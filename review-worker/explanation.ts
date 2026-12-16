import type { Schedule,ScheduleComparison } from "./comparison";

type ExplanationTask = { id:string;label:string;state:string;dependencies:string[] };
type ExplanationCase = {
  id:string;documents:Schedule[];tasks:ExplanationTask[];comparison:ScheduleComparison|null;
};

export function explain(row: ExplanationCase) {
  const current = new Map(row.documents.map(doc=>[doc.schedule,doc.revision]));
  const missing = row.tasks.filter(t=>t.dependencies.length===0 || t.dependencies.some(dep=>!current.has(dep))).map(t=>t.label);
  const reopened = row.tasks.filter(t=>t.state==="Reopened").map(t=>t.label);
  const retained = row.tasks.filter(t=>t.state==="Approved").map(t=>t.label);
  const references = [...new Set([...(row.comparison ? [row.comparison.beforeRevision,row.comparison.afterRevision] : []),...current.values()])];
  const rulesOnly = `${reopened.length} reopened. ${retained.length} approved. ${missing.length} dependency gaps.`;
  const draft = missing.length
    ? `Unknown dependencies for ${missing.join(", ")}. Keep the release on hold and request manual review.`
    : [
      row.comparison && `${row.comparison.beforeRevision} → ${row.comparison.afterRevision} changed ${row.comparison.rows.map(line=>line.id).join(", ") || "no allocations"}.`,
      row.comparison?.beforeTotal===row.comparison?.afterTotal && row.comparison && "The total stayed the same.",
      reopened.length ? `Review ${reopened.join(" and ")} again before release.` : "Check the current partner sign-off.",
      retained.length ? `Retained approvals include ${retained.join(" and ")}.` : undefined,
      references.length && "Evidence " + references.join(", ") + ".",
    ].filter(Boolean).join(" ");
  return {engagement:row.id,certainty:missing.length ? "Unknown" : "Recorded",references,reopened,retained,
    rulesOnly,draft,simulated:true};
}
