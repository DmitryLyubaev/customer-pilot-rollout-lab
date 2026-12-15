const response = await fetch("http://127.0.0.1:5080/api/billing/benchmark", { signal: AbortSignal.timeout(25_000) });
if (!response.ok) throw new Error("Start npm run billing before running the benchmark.");
const result = await response.json();
if (result.visits !== 10000 || result.indexed.missed !== 0 || result.indexed.falseHolds !== 0) {
  throw new Error("The labelled comparison did not match the answer key.");
}
console.log(JSON.stringify(result,null,2));
