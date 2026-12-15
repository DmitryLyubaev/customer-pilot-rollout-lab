import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";

const [provider = "rivergum", visit = "FIN-101", port = "5080"] = process.argv.slice(2);
const client = new Client({ name: "billing-operator", version: "1.0.0" });
try {
  await client.connect(new StdioClientTransport({ command: process.execPath, args: ["mcp/billing.ts", port] }));
  const result = await client.callTool({name: "explain_billing_status", arguments: {provider, visit}});
  const [item] = result.content as { text: string }[];
  if (!item || result.isError) throw new Error(item?.text ?? "Unknown. Billing evidence unavailable.");
  console.log(JSON.stringify(JSON.parse(item.text),null,2));
} finally { await client.close(); }
