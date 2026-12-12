import { createHash } from "node:crypto";
import { readFile } from "node:fs/promises";

try {
  const { files, sha256 } = JSON.parse(await readFile(process.argv[2],"utf8"));
  const names = ["case.json","questions.txt","timeline.json"];
  for (const section of [files,sha256]) {
    if (JSON.stringify(Object.keys(section).sort()) !== JSON.stringify(names)) throw Error();
  }
  for (const name of names) {
    if (typeof files[name] !== "string" ||
      createHash("sha256").update(files[name]).digest("hex").toUpperCase() !== sha256[name]) throw Error();
  }
  const facts = JSON.parse(files["case.json"]);
  if (!/^RG-S-20[234]$/.test(facts.reference) || !Array.isArray(JSON.parse(files["timeline.json"]))) throw Error();
  console.log("Verified three files for", facts.reference, "job", facts.jobId);
} catch {
  console.error("Invalid or changed case bundle. Request a fresh export.");
  process.exitCode = 1;
}
