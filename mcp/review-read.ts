import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";

const [team="wattle",engagement="WL-042",port="8791"]=process.argv.slice(2);
const client=new Client({name:"engagement-review-desk",version:"1.0.0"});
try {
  await client.connect(new StdioClientTransport({command:process.execPath,args:["mcp/review.ts",port]}));
  const result=await client.callTool({name:"explain_engagement",arguments:{team,engagement,actor:team+"-sam"}});
  const [item]=result.content as {text:string}[];
  if (!item || result.isError) throw new Error(item?.text ?? "Unknown evidence");
  console.log(JSON.stringify(JSON.parse(item.text),null,2));
} finally { await client.close(); }
