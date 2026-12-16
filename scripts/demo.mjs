import { spawn, spawnSync } from "node:child_process";
import { createHash, randomBytes } from "node:crypto";
import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";
import { setTimeout as delay } from "node:timers/promises";
import { createInterface } from "node:readline";
import { once } from "node:events";
import { prepareEnterprise } from "./enterprise-prepare.mjs";

const wsl = process.platform === "win32" &&
  spawnSync("docker", ["compose", "version"], { windowsHide: true, stdio: "ignore" }).status !== 0;
const docker = wsl ? "wsl.exe" : "docker";
const enterprise = process.argv.includes("--enterprise");
const compose = [...(wsl ? ["docker", "compose"] : ["compose"]), ...(enterprise ? ["-p", "pilot-enterprise"] : [])];

function run(program, args) {
  const result = spawnSync(program, args, { stdio: "inherit", windowsHide: true });
  if (result.status !== 0) throw result.error ?? Error("Setup failed during " + args.join(" "));
}

if (enterprise && process.argv.includes("--stop")) {
  run(docker, [...compose, "--profile", "operations", "stop"]);
  process.exit(0);
}

const newSchema = () => "pilot_demo_" + randomBytes(10).toString("hex");
const south = process.argv.includes("--south");
const billing = process.argv.includes("--billing");
const review = enterprise || process.argv.includes("--review");
const workerPort = "8791";
const supportPort = "8762";
const env = {
  ...Object.fromEntries(Object.entries(process.env).filter(([key]) =>
    !/^(OTEL_|PILOT_DB_|ASPNETCORE_URLS$)/i.test(key))),
  PILOT_SOUTH: south ? "1" : "0",
  PILOT_BILLING: billing ? "1" : "0",
  PILOT_ENGAGEMENT: review ? "1" : "0",
  PILOT_ENTERPRISE: enterprise ? "1" : "0",
  PILOT_SUPPORT_PORT: enterprise ? supportPort : "",
  PILOT_METRICS_PORT: enterprise ? "19090" : "",
  OTEL_METRIC_EXPORT_INTERVAL: "2000",
  PILOT_SUPPORT_TOKEN: enterprise ? randomBytes(32).toString("hex") : "",
  PILOT_REVIEW_WORKER: review ? "http://127.0.0.1:" + workerPort : "",
  PILOT_DB_SCHEMA: newSchema(),
  OTEL_EXPORTER_OTLP_ENDPOINT: "http://127.0.0.1:14318",
  OTEL_BSP_SCHEDULE_DELAY: "250",
  Logging__LogLevel__Default: "Warning",
  "Logging__LogLevel__Pilot.Release": "Information",
  "Logging__LogLevel__Microsoft.Hosting.Lifetime": "Information",
};
run(docker, [...compose, "up", "-d", "--wait", ...(enterprise ? ["postgres", "aspire", "prometheus", "grafana"] : billing ? ["--build", "postgres", "aspire", "billing-simulator"] : [])]);
const keeper = wsl && spawn(docker, [...compose, "logs", "--follow", "--tail", "0", "postgres"],
  { windowsHide: true, stdio: "ignore" });
let child;
let worker;
let support;
let closing = false;
const input = createInterface({ input: process.stdin });
function start() {
  console.log("Open http://127.0.0.1:5080/#" + (enterprise ? "enterprise" : review ? "review" : billing ? "billing" : south ? "south" : "dispatch") +
    (enterprise ? " after startup. Commands are prepare, restart, reset and quit." :
      " after startup. Type restart to keep this pilot or quit to stop."));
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

async function startSupport() {
  const folder = resolve(".wrangler/enterprise-py");
  const windows = process.platform === "win32";
  const python = resolve(folder, windows ? "Scripts/python.exe" : "bin/python");
  if (!existsSync(python)) run(windows ? "py" : "python3", [...(windows ? ["-3.14"] : []), "-m", "venv", folder]);
  const lock = "enterprise_support/requirements.lock";
  const fingerprint = createHash("sha256").update(readFileSync(lock)).digest("hex");
  const marker = resolve(folder, "requirements.sha256");
  if (!existsSync(marker) || readFileSync(marker, "utf8") !== fingerprint) {
    run(python, ["-m", "pip", "install", "--disable-pip-version-check", "-r", lock]);
    writeFileSync(marker, fingerprint);
  }
  support = spawn(python, ["-m", "uvicorn", "enterprise_support.app:app", "--host", "127.0.0.1", "--port", supportPort],
    { env: { ...env, ENTERPRISE_WORKER_PORT:workerPort, LANGSMITH_TRACING:"false", LANGCHAIN_TRACING_V2:"false" },
      windowsHide:true, stdio:["ignore","inherit","inherit"] });
  const deadline = Date.now() + 15_000;
  while(Date.now() < deadline && support.exitCode === null) {
    try {
      if ((await fetch("http://127.0.0.1:" + supportPort + "/health", { signal:AbortSignal.timeout(800) })).ok) return;
    } catch { /* Wait for the local support process. */ }
    await delay(200);
  }
  throw new Error("Local support process did not become ready.");
}

function startWorker() {
    const running = spawn(process.execPath, ["node_modules/wrangler/bin/wrangler.js", "dev", "--config",
      "review-worker/wrangler.jsonc", "--local", "--ip", "127.0.0.1", "--port", workerPort,
      "--var", "REVIEW_API:http://127.0.0.1:5080", "--var", "REVIEW_OTLP:http://127.0.0.1:14318"],
      { env: { ...env, WRANGLER_SEND_METRICS:"false", WRANGLER_HIDE_BANNER:"true",
          ...(enterprise ? { CLOUDFLARE_CF_FETCH_ENABLED:"false" } : {}) },
        windowsHide:true, stdio:["ignore","inherit","inherit"] });
    worker = running;
    running.on("exit", code => {
      if (worker === running && !closing) {
        process.exitCode = code || 1;
        input.close();
      }
    });
}

async function stopWorker() {
  const running = worker;
  worker = undefined;
  if (!running || running.exitCode !== null || running.signalCode !== null) return;
  const exited=once(running,"exit");
  running.kill();
  await exited;
}

try {
  if (!enterprise || !existsSync("node_modules/wrangler/bin/wrangler.js"))
    run(process.execPath, [process.env.npm_execpath, "ci", "--no-audit", "--no-fund"]);
  run(process.execPath, [process.env.npm_execpath, "run", "build"]);
  if (review) startWorker();
  if (enterprise) await startSupport();
  start();
  if (enterprise && process.argv.includes("--prepare")) await prepareEnterprise();
  for await (const command of input) {
    const selected=command.trim();
    if (selected === "quit") break;
    if (enterprise && selected === "prepare") {
      try { await prepareEnterprise(); }
      catch (error) { console.error(error.message); }
    }
    if (selected === "restart" || enterprise && selected === "reset") {
      await stop();
      if (enterprise) await stopWorker();
      if (selected === "reset") {
        env.PILOT_DB_SCHEMA=newSchema();
        console.log("Created a fresh synthetic fixture. Open a new browser session.");
      }
      if (enterprise) startWorker();
      start();
    }
  }
} finally {
  closing = true;
  await stop();
  await stopWorker();
  if (support && support.exitCode === null && support.signalCode === null) {
    const exited=once(support,"exit");
    support.kill();
    await exited;
  }
  if (keeper) keeper.kill();
  input.close();
  if (enterprise) run(docker,[...compose,"--profile","operations","stop"]);
}
