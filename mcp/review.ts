import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { z } from "zod";

const port=Number(process.argv[2] ?? 8791);
if (!Number.isInteger(port) || port<1024 || port>65535) throw new Error("Invalid loopback port");
const server=new McpServer({ name:"engagement-evidence",version:"1.0.0" });
server.registerTool("explain_engagement",{
  description:"Read synthetic engagement evidence and a simulated draft explanation.",
  annotations:{readOnlyHint:true,destructiveHint:false,openWorldHint:false},
  inputSchema:z.strictObject({
    team:z.enum(["wattle","banksia"]), engagement:z.string().regex(/^WL-\d{3}$/),
    actor:z.string().regex(/^(wattle|banksia)-(preparer|sam|lee|partner)$/),
  }),
},async ({team,engagement,actor})=>{
  try {
    const response=await fetch("http://127.0.0.1:"+port+"/teams/"+team+"/"+engagement+"/explanation",
      {headers:{"X-Review-Actor":actor},redirect:"error",signal:AbortSignal.timeout(5000)});
    if (!response.ok) throw new Error("Evidence unavailable");
    return {content:[{type:"text",text:JSON.stringify(await response.json())}]};
  } catch {
    return {isError:true,content:[{type:"text",text:"Unknown evidence. Preserve the release hold."}]};
  }
});
server.registerTool("read_enterprise_evidence",{
  description:"Read scoped synthetic case, review, cutover and receipt evidence.",
  annotations:{readOnlyHint:true,destructiveHint:false,openWorldHint:false},
  inputSchema:z.strictObject({
    unit:z.enum(["harbour","ridge","plains"]), reference:z.string().regex(/^(KR|ALT)-\d{3}$/),
    actor:z.string().regex(/^(harbour|ridge|plains)-(preparer|sam|lee|partner)$/),
  }),
},async ({unit,reference,actor})=>{
  try {
    const response=await fetch("http://127.0.0.1:"+port+"/enterprise/"+unit+"/evidence/"+reference,
      {headers:{"X-Review-Actor":actor},redirect:"error",signal:AbortSignal.timeout(4000)});
    if (!response.ok) throw new Error("Scoped evidence unavailable");
    return {content:[{type:"text",text:JSON.stringify(await response.json())}]};
  } catch {
    return {isError:true,content:[{type:"text",text:"Scoped evidence unavailable. Preserve the existing hold."}]};
  }
});
await server.connect(new StdioServerTransport());
