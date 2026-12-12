import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";

const client = new Client({ name:"south-desk", version:"1.0.0" });
try {
  await client.connect(new StdioClientTransport({ command: process.execPath, args: ["mcp/server.ts"] }));
  for (const { name } of (await client.listTools()).tools) {
    const result = await client.callTool({ name, arguments:{ reference:process.argv[2] ?? "RG-S-203" } });
    if (result.isError) throw new Error("Select a prepared South pilot job.");
    const [item] = result.content as { text:string }[];
    console.log(name, JSON.parse(item!.text));
  }
} finally { await client.close(); }
