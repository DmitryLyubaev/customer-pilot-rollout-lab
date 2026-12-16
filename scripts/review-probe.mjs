import assert from "node:assert/strict";

const origin = process.argv[2] ?? "http://127.0.0.1:8791";
const response = await fetch(origin + "/version", { signal: AbortSignal.timeout(8000) });
assert.equal(response.status, 200);
const body = await response.json();
assert.match(body.version, /^1\.0\.0\.\d+$/);
console.log("Local Hono Worker reached ASP.NET Core " + body.version);
