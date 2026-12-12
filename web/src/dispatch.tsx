import { useEffect, useState } from "react";
import { errorMessage, request } from "./shared";
import "./dispatch.css";

export type Depot = { depot: string; route: string; zone: string };
export type Draft = { id: number; rows: Depot[] };
export const path = "/api/rivergum/";
export const operator = { "X-Pilot-Role": "operator" };
const broken = "depot,route,zone\nNorth,,Bad/Zone\nNorth,BNE-S,Australia/Brisbane";
const corrected = "depot,route,zone\nNorth,BNE-N,Australia/Brisbane\nSouth,BNE-S,Australia/Brisbane";

type Visit = { booking: string; route: string; visit: string };
type Examples = { passed: boolean; evidence: string; rows: { expected: Visit; actual: Visit; differences: string[] }[] };

export function DispatchView() {
  const [csv, setCsv] = useState(broken);
  const [draft, setDraft] = useState<Draft>();
  const [preview, setPreview] = useState<{ rows: Depot[]; errors: string[] }>();
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [examples, setExamples] = useState<Examples>();
  const [check, setCheck] = useState<{ id: number; passed: boolean; contract: string; action: string }>();

  function edit(value: string) {
    setPreview(undefined);
    setCsv(value);
  }
  async function run(action: () => Promise<void>) {
    setBusy(true);
    setError("");
    try { await action(); }
    catch (reason) { setError(errorMessage(reason)); }
    finally { setBusy(false); }
  }
  async function load() {
    setExamples(undefined);
    setDraft(await request<Draft>(path + "draft"));
    setCheck(await request(path + "checks"));
  }
  useEffect(() => { void run(load); }, []);

  return <main className="workspace dispatch">
    {error && <p role="alert" className="text-bad">{error}</p>}
    <section className="panel">
      <h2>Depot setup</h2>
      <div className="actions">
        <button onClick={() => edit(broken)}>Broken CSV</button>
        <button onClick={() => edit(corrected.replace("Brisbane", "Sydney"))}>Sydney mapping</button>
        <button onClick={() => edit(corrected)}>Brisbane mapping</button>
        <label>Open CSV<input type="file" accept=".csv" onChange={async event => {
          const file = event.target.files?.[0];
          if (file) edit(await file.text());
        }}/></label>
      </div>
      <label>Depot file<textarea rows={3} value={csv} onChange={event => edit(event.target.value)}/></label>
      <div className="actions">
        <button disabled={busy} onClick={() => run(async () => setPreview(await request(path + "validate", { csv }, operator)))}>Preview CSV</button>
        <button className="primary" disabled={busy || !preview || preview.errors.length > 0} onClick={() => run(async () => {
          await request(path + "draft", { csv }, operator);
          setPreview(undefined);
          await load();
        })}>Save draft</button>
      </div>
      {preview && (preview.errors.length ? <ul role="alert" className="text-bad">{preview.errors.map(message =>
        <li key={message}>{message}</li>)}</ul> : <p>Ready to import {preview.rows.length} depots</p>)}
      {draft && draft.id > 0 && <>
        <h3>Draft {draft.id}</h3>
        <table><thead><tr><th>Depot</th><th>Route</th><th>Zone</th><th>Dispatch</th></tr></thead>
          <tbody>{draft.rows.map(row => <tr key={row.depot}>
            <th>{row.depot}</th><td>{row.route}</td><td>{row.zone}</td><td>Manual</td>
          </tr>)}</tbody>
        </table>
      </>}
    </section>
    {draft && draft.id > 0 && <section className="panel">
      <h2>Dispatcher connection</h2>
      <div className="actions">
        <button className="primary" disabled={busy} onClick={() => run(async () => {
          await request(path + "preflight", { draftId: draft.id }, operator);
          await load();
        })}>Run preflight</button>
        <label>Simulate partner<select defaultValue="" onChange={event => {
          const fault = event.target.value;
          void run(async () => {
            await request(path + "fixture", { fault }, { "X-Pilot-Role": "partner" });
            await load();
          });
        }}><option value="" disabled>Choose fixture</option>
          {["Ready", "MissingRoute", "NoLookup", "Incompatible"].map(name => <option key={name}>{name}</option>)}
        </select></label>
      </div>
      <p>{check?.passed ? "Preflight passed · " + check.contract : check?.action}</p>
      <button disabled={busy || !check?.passed} onClick={() => run(async () =>
        setExamples(await request<Examples>(path + "preview")))}>Compare examples</button>
      {examples && <table aria-label="Visit examples">
        <thead><tr><th>Visit at 03:00 UTC</th><th>Expected route and local time</th><th>Proposed</th><th>Differences</th></tr></thead>
        <tbody>{examples.rows.map(({ expected, actual, differences }) =>
          <tr key={expected.booking} className={differences.length ? "failed-row" : ""}>
            <th>{expected.booking}</th><td>{expected.route} · {expected.visit}</td>
            <td>{actual.route} · {actual.visit}</td><td>{differences.join(", ") || "Match"}</td>
          </tr>)}</tbody>
      </table>}
    </section>}
  </main>;
}
