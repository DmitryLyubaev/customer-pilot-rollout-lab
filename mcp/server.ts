import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { z } from "zod";

const port = Number(process.argv[2] ?? 5080);
if (!Number.isInteger(port) || port < 1024 || port > 65535) throw new Error("Invalid local lab port");
const server = new McpServer({ name: "south-support", version: "1.0.0" });
const inputSchema = z.strictObject({ reference: z.enum(["RG-S-202", "RG-S-203", "RG-S-204"]) });

for (const name of ["get_job_timeline", "explain_assignment_block"] as const) {
  server.registerTool(name, {
    description: name === "get_job_timeline" ? "Read a South visit and its recorded timeline."
      : "Explain whether a change needs review, with the evidence age.",
    annotations: { readOnlyHint: true, openWorldHint: false },
    inputSchema,
  }, async ({ reference }) => {
    try {
      const response = await fetch("http://127.0.0.1:" + port + "/api/south/support/" + reference,
        { method: "GET", headers: { "X-Pilot-Role":"operator" }, redirect:"error", signal:AbortSignal.timeout(4000) });
      if (!response.ok) throw new Error();
      const { timeline, ...facts } = await response.json();
      const result = name === "get_job_timeline" ? { ...facts, timeline } : facts;
      return { content: [{ type:"text", text:JSON.stringify(result) }] };
    } catch {
      return { isError:true, content:[{ type:"text", text:"South evidence is unavailable. Keep the assignment." }] };
    }
  });
}
await server.connect(new StdioServerTransport());
