import { Hono, type Context } from "hono";
import { z } from "zod";

type WorkerEnv = { Bindings: { REVIEW_API: string } };
const app = new Hono<WorkerEnv>();
type ReviewContext = Context<WorkerEnv>;

async function upstream(c: ReviewContext, path: string, body?: object) {
  try {
    const base = new URL(c.env.REVIEW_API);
    if (base.protocol !== "http:" || base.hostname !== "127.0.0.1") throw new Error("Local API required");
    const response = await fetch(new URL(path,base), {
      method: body ? "POST" : "GET",
      body: body ? JSON.stringify(body) : undefined,
      headers: {
        ...(body ? { "content-type":"application/json" } : {}),
        "X-Review-Actor":c.req.header("X-Review-Actor") ?? "",
      },
      redirect:"manual", signal:AbortSignal.timeout(4000),
    });
    if ((response.status >= 300 && response.status < 400) || response.status >= 500)
      throw new Error("Upstream request failed");
    return new Response(response.body,{ status:response.status,headers:{ "content-type":"application/json", "cache-control":"no-store" } });
  } catch (error) {
    console.warn("Local engagement API unavailable", error instanceof Error ? error.message : "Unknown error");
    return c.json({ code:"upstream_unavailable",error:"Review API unavailable. Keep report release on hold.",releaseBlocked:true },503);
  }
}

const teamPath = (team: string) => "/api/engagements/" + encodeURIComponent(team);
app.get("/version", c => upstream(c,"/api/version"));
app.get("/teams/:team",c => upstream(c,teamPath(c.req.param("team"))));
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
export default app;
