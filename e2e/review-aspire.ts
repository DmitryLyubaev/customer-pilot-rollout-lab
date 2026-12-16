import { expect } from "@playwright/test";
import type { Span } from "./south-aspire";

type Dashboard = { data?: { resourceSpans?: { scopeSpans?: { spans?: Span[] }[] }[] } };

export async function reviewTrace(operation:string,recovered:boolean) {
  let proof:object|undefined;
  await expect.poll(async()=>{
    const response=await fetch("http://127.0.0.1:18888/api/telemetry/traces?limit=1000");
    if (!response.ok) return false;
    const dashboard:Dashboard=await response.json();
    const spans=(dashboard.data?.resourceSpans ?? []).flatMap(r=>(r.scopeSpans ?? []).flatMap(s=>s.spans ?? []));
    const tagged=(name:string)=>spans.filter(span=>span.name===name &&
      span.attributes?.some(a=>a.key==="review.operation" && a.value.stringValue===operation));
    const commits=tagged("engagement.release").filter(span=>span.status?.code===2 &&
      span.attributes?.some(a=>a.key==="review.outcome" && a.value.stringValue==="Committed"));
    if (commits.length!==1) return false;
    const [release]=commits;
    const worker=(traceId:string|undefined)=>spans.find(s=>s.name==="engagement.worker" && s.traceId===traceId);
    if (!release || release.status?.code!==2 || !worker(release.traceId) ||
       !release.attributes?.some(a=>a.key==="review.outcome" && a.value.stringValue==="Committed")) return false;
    const lookup=tagged("engagement.receipt.lookup").find(span=>span.traceId!==release.traceId &&
      span.links?.some(link=>link.traceId===release.traceId && link.spanId===release.spanId));
    if (recovered && (!lookup || lookup.traceId===release.traceId || !worker(lookup.traceId) ||
        !lookup.links?.some(l=>l.traceId===release.traceId && l.spanId===release.spanId))) return false;
    const selected=[worker(release.traceId),release,worker(lookup?.traceId),lookup].filter((span):span is Span=>!!span);
    proof={ operation,releaseStatus:release.status.code,outcome:"Committed",
      spans:selected.map(({name,traceId,spanId,parentSpanId,links})=>({name,traceId,spanId,parentSpanId,links})) };
    return true;
  },{ timeout:18_000, message:"Record Worker and API spans with the original release operation" }).toBe(true);
  return proof;
}
