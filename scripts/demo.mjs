import { spawn, spawnSync } from "node:child_process";
import { randomBytes } from "node:crypto";
import { createInterface } from "node:readline";
import { once } from "node:events";

const wsl = process.platform === "win32" &&
  spawnSync("docker", ["compose", "version"], { windowsHide: true, stdio: "ignore" }).status !== 0;
const docker = wsl ? "wsl.exe" : "docker";
const compose = wsl ? ["docker", "compose"] : ["compose"];

function run(program, args) {
  const result = spawnSync(program, args, { stdio: "inherit", windowsHide: true });
  if (result.status !== 0) throw result.error ?? Error("Setup failed during " + args.join(" "));
}

const south = process.argv.includes("--south");
const billing = process.argv.includes("--billing");
const enterprise = process.argv.includes("--enterprise");
const review = enterprise || process.argv.includes("--review");
const workerPort = "8791";
const env = {
  ...Object.fromEntries(Object.entries(process.env).filter(([key]) =>
    !/^(OTEL_|PILOT_DB_|ASPNETCORE_URLS$)/i.test(key))),
  PILOT_SOUTH: south ? "1" : "0",
  PILOT_BILLING: billing ? "1" : "0",
  PILOT_ENGAGEMENT: review ? "1" : "0",
  PILOT_ENTERPRISE: enterprise ? "1" : "0",
  PILOT_REVIEW_WORKER: review ? "http://127.0.0.1:" + workerPort : "",
  PILOT_DB_SCHEMA: "pilot_demo_" + randomBytes(10).toString("hex"),
  OTEL_EXPORTER_OTLP_ENDPOINT: "http://127.0.0.1:14318",
  OTEL_BSP_SCHEDULE_DELAY: "250",
  Logging__LogLevel__Default: "Warning",
  "Logging__LogLevel__Microsoft.Hosting.Lifetime": "Information",
};
run(docker, [...compose, "up", "-d", "--wait", ...(billing ? ["--build", "postgres", "aspire", "billing-simulator"] : [])]);
const keeper = wsl && spawn(docker, [...compose, "logs", "--follow", "--tail", "0", "postgres"],
  { windowsHide: true, stdio: "ignore" });
let child;
let worker;
let closing = false;
const input = createInterface({ input: process.stdin });
function start() {
  console.log("Open http://127.0.0.1:5080/#" + (enterprise ? "enterprise" : review ? "review" : billing ? "billing" : south ? "south" : "dispatch") +
    " after startup. Type restart to keep this pilot or quit to stop.");
  const app = spawn("dotnet", ["server/bin/Release/net10.0/PilotRollout.dll", "--urls", "http://127.0.0.1:5080"],
    { env, windowsHide: true, stdio: ["ignore", "inherit", "inherit"] });
  child = app;
  app.on("exit", code => {
    if (child === app && !closing) {
      process.exitCode = code ?? 1;
      input.close();
    }
  });
}
async function stop() {
  const app = child;
  child = undefined;
  if (!app || app.exitCode !== null || app.signalCode !== null) return;
  const exited = once(app, "exit");
  app.kill();
  await exited;
}

try {
  run(process.execPath, [process.env.npm_execpath, "ci", "--no-audit", "--no-fund"]);
  run(process.execPath, [process.env.npm_execpath, "run", "build"]);
  if (review) {
    worker = spawn(process.execPath, ["node_modules/wrangler/bin/wrangler.js", "dev", "--config",
      "review-worker/wrangler.jsonc", "--local", "--ip", "127.0.0.1", "--port", workerPort,
      "--var", "REVIEW_API:http://127.0.0.1:5080", "--var", "REVIEW_OTLP:http://127.0.0.1:14318"],
      { env: { ...env, WRANGLER_SEND_METRICS:"false", WRANGLER_HIDE_BANNER:"true" },
        windowsHide:true, stdio:["ignore","inherit","inherit"] });
    worker.on("exit", code => {
      if (!closing) {
        process.exitCode = code || 1;
        input.close();
      }
    });
  }
  start();
  for await (const command of input) {
    if (command.trim() === "quit") break;
    if (command.trim() === "restart") {
      await stop();
      start();
    }
  }
} finally {
  closing = true;
  await stop();
  if (worker && worker.exitCode === null && worker.signalCode === null) {
    const exited=once(worker,"exit");
    worker.kill();
    await exited;
  }
  if (keeper) keeper.kill();
  input.close();
}
