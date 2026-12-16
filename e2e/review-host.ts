import { spawn, type ChildProcess } from "node:child_process";
import { createServer } from "node:net";
import { once } from "node:events";
import { LabServer } from "./backend";

export async function freeReviewPort() {
  const server = createServer().listen(0,"127.0.0.1");
  await once(server,"listening");
  const address = server.address();
  if (!address || typeof address === "string") throw new Error("Loopback port unavailable");
  await new Promise<void>((resolve,reject) => server.close(error => error ? reject(error) : resolve()));
  return address.port;
}

export class ReviewLab {
  constructor(private readonly enterprise = false, private readonly extraEnvironment: Record<string,string> = {}) {}
  private readonly api = new LabServer(false);
  private worker?: ChildProcess;
  private workerPort?: number;
  get origin() { return this.api.origin; }
  get gatewayPort() { return this.workerPort!; }

  async start() {
    this.workerPort ??= await freeReviewPort();
    await this.api.start(undefined, {
      ...this.extraEnvironment,
      PILOT_ENGAGEMENT:"1", PILOT_ENTERPRISE:this.enterprise ? "1" : "0", PILOT_REVIEW_WORKER:"http://127.0.0.1:" + this.workerPort,
    });
    let workerLog = "";
    this.worker = spawn(process.execPath,["node_modules/wrangler/bin/wrangler.js","dev","--config",
      "review-worker/wrangler.jsonc","--local","--ip","127.0.0.1","--port",String(this.workerPort),
      "--var","REVIEW_API:" + this.api.origin,
      ...(process.env.REVIEW_VERIFY_ASPIRE==="1" ? ["--var","REVIEW_OTLP:http://127.0.0.1:14318"] : [])],
      { env:{...process.env,WRANGLER_SEND_METRICS:"false",WRANGLER_HIDE_BANNER:"true"}, windowsHide:true,
        stdio:["ignore","pipe","pipe"] });
    this.worker.stdout?.on("data",bytes => {workerLog = (workerLog + String(bytes)).slice(-3000);});
    this.worker.stderr?.on("data",bytes => {workerLog = (workerLog + String(bytes)).slice(-3000);});
    const startupBudget = process.platform === "win32" ? 70_000 : 35_000;
    const deadline = Date.now()+startupBudget;
    try {
      while (Date.now()<deadline && this.worker.exitCode===null) {
        try {
          const probeBudget = Math.min(8_000,Math.max(1,deadline-Date.now()));
          const check = await fetch(this.api.origin + "/review-gateway/version",{ signal:AbortSignal.timeout(probeBudget) });
          if (check.ok) return;
        } catch { /* Workerd is still starting. */ }
        await new Promise(resolve => setTimeout(resolve,200));
      }
      throw new Error("Review Worker unavailable after waiting up to " + startupBudget + " ms\n" + workerLog);
    } catch(error) {
      await this.stop();
      throw error;
    }
  }

  async stop() {
    const worker = this.worker;
    this.worker = undefined;
    if (worker && worker.exitCode===null && worker.signalCode===null) {
      const exited = once(worker,"exit");
      worker.kill();
      await exited;
    }
    await this.api.stop();
  }
}
