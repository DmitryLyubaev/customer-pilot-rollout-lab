import { Hono, type Context } from "hono";
import { z } from "zod";
import { compareSchedules } from "./comparison";
import { explain } from "./explanation";
import { traceFor,traceWorker } from "./trace";

type WorkerEnv = { Bindings: { REVIEW_API: string; REVIEW_OTLP?:string } };
const app = new Hono<WorkerEnv>();
type ReviewContext = Context<WorkerEnv>;

async function upstream(c: ReviewContext, path: string, body?: object) {
  const span=traceFor(c.req.header("traceparent"));
  let status=503;
  try {
    const base = new URL(c.env.REVIEW_API);
    if (base.protocol !== "http:" || base.hostname !== "127.0.0.1") throw new Error("Local API required");
    const response = await fetch(new URL(path,base), {
      method: body ? "POST" : "GET",
      body: body ? JSON.stringify(body) : undefined,
      headers: {
        ...(body ? { "content-type":"application/json" } : {}),
        "X-Review-Actor":c.req.header("X-Review-Actor") ?? "",
        traceparent:span.header,
      },
      redirect:"manual", signal:AbortSignal.timeout(4000),
    });
    status=response.status;
    if (response.status === 503 && body && path.startsWith("/api/engagements/") && path.endsWith("/release")) {
      const detail=await response.clone().json().catch(()=>null) as {code?:string}|null;
      if (detail?.code === "partner_unavailable")
        return new Response(response.body,{status:503,headers:{"content-type":"application/json","cache-control":"no-store"}});
    }
    if ((response.status >= 300 && response.status < 400) || response.status >= 500)
      throw new Error("Upstream request failed");
    return new Response(response.body,{ status:response.status,headers:{ "content-type":"application/json", "cache-control":"no-store" } });
  } catch (error) {
    console.warn("Local engagement API unavailable", error instanceof Error ? error.message : "Unknown error");
    return c.json({ code:"upstream_unavailable",error:"Review API unavailable or release outcome unknown. Keep the hold and check the original operation.",releaseBlocked:true },503);
  } finally {
    if (c.env.REVIEW_OTLP) c.executionCtx.waitUntil(traceWorker(c.env.REVIEW_OTLP,span,path,status));
  }
}

const teamPath = (team: string) => "/api/engagements/" + encodeURIComponent(team);
app.get("/version", c => upstream(c,"/api/version"));
const viewSchema=z.looseObject({ cases:z.array(z.looseObject({ documents:z.array(z.looseObject({
  schedule:z.string(),revision:z.string(),lines:z.array(z.object({id:z.string(),cents:z.int()})),
})) })) });
app.get("/teams/:team",async c => {
  const response=await upstream(c,teamPath(c.req.param("team")));
  if (!response.ok) return response;
  const view=viewSchema.safeParse(await response.json().catch(()=>null));
  if (!view.success) return c.json({code:"invalid_upstream",error:"Review evidence unavailable. Keep release on hold.",releaseBlocked:true},503);
  return c.json({...view.data,cases:view.data.cases.map(row=>{
    const bank = row.documents.filter(d=>d.schedule==="B").slice(-2);
    return {...row,comparison:bank[0] && bank[1] ? compareSchedules(bank[0],bank[1]) : null};
  })});
});
app.get("/teams/:team/fixture",c => upstream(c,teamPath(c.req.param("team")) + "/fixture"));
app.post("/teams/:team/import", async c => {
  const input = z.strictObject({csv:z.string().min(1).max(32000),dryRun:z.boolean()})
    .safeParse(await c.req.json().catch(() => null));
  if (!input.success) return c.json({error:"Supply a synthetic CSV and dry-run flag."},400);
  return upstream(c,teamPath(c.req.param("team")) + "/import",input.data);
});
const evidenceSchema = z.strictObject({
  schedule:z.enum(["B","F"]), reason:z.string().trim().min(1).max(160),
  lines:z.array(z.strictObject({id:z.string().regex(/^[A-Za-z0-9_-]{1,48}$/),cents:z.int().min(0).max(2147483647)})).min(1).max(100),
});
app.post("/teams/:team/:id/evidence", async c => {
  const input=evidenceSchema.safeParse(await c.req.json().catch(() => null));
  if (!input.success) return c.json({error:"Supply a schedule with stable IDs and integer cents."},400);
  return upstream(c,teamPath(c.req.param("team")) + "/" + encodeURIComponent(c.req.param("id")) + "/evidence",input.data);
});
const explanationSchema=z.looseObject({
  id:z.string(), documents:z.array(z.object({schedule:z.string(),revision:z.string(),lines:z.array(z.object({id:z.string(),cents:z.int()}))})),
  tasks:z.array(z.object({id:z.string(),label:z.string(),state:z.string(),dependencies:z.array(z.string())})),
});
app.get("/teams/:team/:id/explanation",async c=>{
  const response=await upstream(c,teamPath(c.req.param("team")));
  if (!response.ok) return response;
  const view=viewSchema.safeParse(await response.json().catch(()=>null));
  const row=explanationSchema.safeParse(view.success ? view.data.cases.find(r=>r.id===c.req.param("id")) : null);
  if (!row.success) return c.json({code:"unknown_evidence",error:"Unknown engagement evidence. Keep release on hold.",releaseBlocked:true},404);
  const bank=row.data.documents.filter(d=>d.schedule==="B").slice(-2);
  return c.json(explain({...row.data,comparison:bank[0] && bank[1] ? compareSchedules(bank[0],bank[1]) : null}));
});
const commandSchemas: Record<string,z.ZodType> = {
  submit:z.strictObject({task:z.string().min(1),version:z.int().positive(),reason:z.string().trim().min(1).max(160),
    evidence:z.array(z.strictObject({schedule:z.string(),revision:z.string(),digest:z.string()})).max(8)}),
  "sign-off":z.strictObject({revision:z.int().positive(),reason:z.string().trim().min(1).max(160)}),
};
commandSchemas.approve=commandSchemas.submit!;
commandSchemas.reassign=z.strictObject({task:z.string().min(1),version:z.int().positive(),to:z.string().min(1),reason:z.string().trim().min(1).max(160)});
commandSchemas.release=z.strictObject({revision:z.int().positive(),signOff:z.uuid(),operation:z.uuid(),loseReply:z.boolean().optional()});
app.post("/teams/:team/advance",async c=>{
  const input=z.strictObject({minutes:z.int().min(1).max(10080)}).safeParse(await c.req.json().catch(()=>null));
  if (!input.success) return c.json({error:"Supply a positive simulated minute increment."},400);
  return upstream(c,teamPath(c.req.param("team"))+"/advance",input.data);
});
app.post("/teams/:team/uat",c=>upstream(c,teamPath(c.req.param("team"))+"/uat",{}));
app.post("/teams/:team/pilot",async c=>{
  const input=z.strictObject({action:z.enum(["pause","enable"]),uat:z.uuid().nullable()}).safeParse(await c.req.json().catch(()=>null));
  if (!input.success) return c.json({error:"Choose pause or enable with a team UAT record."},400);
  return upstream(c,teamPath(c.req.param("team"))+"/pilot",input.data);
});
app.get("/teams/:team/measures",c=>upstream(c,teamPath(c.req.param("team"))+"/measures"));
app.get("/teams/:team/:id/receipt/:op",c=>{
  const operation=z.uuid().safeParse(c.req.param("op"));
  if (!operation.success) return c.json({error:"Use the original operation ID."},400);
  return upstream(c,teamPath(c.req.param("team"))+"/"+encodeURIComponent(c.req.param("id"))+"/receipt/"+operation.data);
});
app.post("/teams/:team/:id/:command",async c => {
  const command=c.req.param("command"), schema=commandSchemas[command];
  if (!Object.hasOwn(commandSchemas,command) || !schema) return c.json({error:"Unknown review command."},404);
  const input=schema.safeParse(await c.req.json().catch(()=>null));
  if (!input.success) return c.json({error:"Review request is missing current evidence or a valid reason."},400);
  return upstream(c,teamPath(c.req.param("team")) + "/" + encodeURIComponent(c.req.param("id")) + "/" + command,
    input.data as object);
});
const enterprisePath = (unit: string) => "/api/enterprise/" + encodeURIComponent(unit);
app.get("/enterprise/:unit", c => upstream(c,enterprisePath(c.req.param("unit"))));
app.get("/enterprise/:unit/adoption", c => upstream(c,enterprisePath(c.req.param("unit"))+"/adoption"));
app.get("/enterprise/:unit/operations", c => upstream(c,enterprisePath(c.req.param("unit"))+"/operations"));
app.get("/enterprise/:unit/decision", c => upstream(c,enterprisePath(c.req.param("unit"))+"/decision"));
app.get("/enterprise/:unit/evidence/:reference", c =>
  upstream(c,enterprisePath(c.req.param("unit"))+"/evidence/"+encodeURIComponent(c.req.param("reference"))));
app.post("/enterprise/:unit/:action", async c => {
  const input = z.record(z.string(), z.unknown()).safeParse(await c.req.json().catch(() => null));
  if (!input.success) return c.json({error:"Send an enterprise request object."},400);
  return upstream(c,enterprisePath(c.req.param("unit")) + "/" + encodeURIComponent(c.req.param("action")),input.data);
});
export default app;
