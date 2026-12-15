import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { z } from "zod";

const port = Number(process.argv[2] ?? 5080);
if (!Number.isInteger(port) || port < 1024 || port > 65535) throw new Error("Invalid local lab port");

const server = new McpServer({ name: "billing-support", version: "1.0.0" });
server.registerTool("explain_billing_status", {
  description: "Read the recorded invoice evidence and safe next step for one synthetic visit.",
  annotations: { readOnlyHint: true, destructiveHint: false, openWorldHint: false },
  inputSchema: z.strictObject({ provider: z.string().regex(/^[a-z][a-z0-9_-]{0,47}$/), visit: z.string().regex(/^[A-Z0-9-]{1,48}$/) }),
}, async ({provider, visit}) => {
  try {
    const response = await fetch("http://127.0.0.1:" + port + "/api/billing/" + provider + "/support/" + visit, {
      method: "GET", headers: { "X-Pilot-Role": "operator" }, redirect: "error", signal: AbortSignal.timeout(3500),
    });
    if (!response.ok) throw new Error("Evidence unavailable");
    return { content: [{ type: "text", text: JSON.stringify(await response.json()) }] };
  } catch {
    return { isError: true, content: [{ type: "text", text: "Unknown. Evidence unavailable for this provider and visit." }] };
  }
});
await server.connect(new StdioServerTransport());
