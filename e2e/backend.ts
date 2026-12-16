import { spawn, type ChildProcessWithoutNullStreams } from "node:child_process";
import { randomBytes } from "node:crypto";
import { once } from "node:events";
import { resolve } from "node:path";

export class LabServer {
  constructor(private readonly south = false) {}
  private readonly schema = "pilot_test_" + randomBytes(8).toString("hex");
  private child: ChildProcessWithoutNullStreams | undefined;
  origin = "";

  async start(cwd = process.cwd(), overrides: Record<string,string> = {}) {
    const child = spawn("dotnet", [resolve("server/bin/Release/net10.0/PilotRollout.dll"), "--urls", "http://127.0.0.1:0"], {
      cwd,
      env: { ...process.env, PILOT_DB_SCHEMA: this.schema, PILOT_SOUTH: this.south ? "1" : "0", ...overrides },
      windowsHide: true,
    });
    this.child = child;
    let log = "";
    child.stderr.on("data", chunk => { log += String(chunk); });
    try {
      this.origin = await new Promise<string>((resolve, reject) => {
        const timer = setTimeout(() => reject(new Error(`Server startup timed out. ${log}`)), 12_000);
        child.stdout.on("data", chunk => {
          log += String(chunk);
          const address = /Now listening on: (http:\/\/127\.0\.0\.1:\d+)[\r\n]/.exec(log)?.[1];
          if (address) {
            clearTimeout(timer);
            resolve(address);
          }
        });
        child.once("error", error => {
          clearTimeout(timer);
          reject(error);
        });
        child.once("exit", code => {
          clearTimeout(timer);
          reject(new Error(`Server exited (${code}). ${log}`));
        });
      });
    } catch (error) {
      await this.stop();
      throw error;
    }
  }

  async stop() {
    const child = this.child;
    this.child = undefined;
    if (!child || child.exitCode !== null || child.signalCode !== null) return;
    const closed = once(child, "close");
    child.kill();
    await closed;
  }
}
