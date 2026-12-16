import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";

const [unit, reference, actor, port = "8791"] = process.argv.slice(2);
const client = new Client({name: "enterprise-support-desk", version: "1.0.0"});
try {
  await client.connect(new StdioClientTransport({command: process.execPath, args: ["mcp/review.ts", port]}));
  const result = await client.callTool({name: "read_enterprise_evidence", arguments: {unit, reference, actor}}, undefined, {timeout: 4500});
  const [item] = result.content as {text: string}[];
  if (!item || result.isError) throw new Error("Scoped evidence unavailable");
  console.log(JSON.stringify(JSON.parse(item.text)));
} finally {
  await client.close();
}
