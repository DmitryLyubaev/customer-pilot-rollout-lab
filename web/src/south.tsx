import { useEffect, useState } from "react";
import { request, errorMessage } from "./shared";
import "./south.css";
import { Shift } from "./shift";
import { FieldBoard, type Job, type Visit } from "./field-board";

type State = {
  ready: boolean;
  mode: string; failures: number; probePassed: boolean;
  decisions: { mode: string; actor: string; seconds: number; reason: string }[];
  jobs: Job[];
  seconds: number;
  signoffs: { review: { mapId: string; reason: string } }[];
  active?: { id: string; name: string };
  candidate?: { id: string; name: string; passed: boolean; contract: string;
    rows: { code: string; expected: string; proposed: string; impact: string }[] };
  previews: { name: string; passed: boolean }[];
};
type Board = { enabled: boolean; state: State; rows: Visit[]; north?: { matched: number; expected: number } };
export type Run = (path?: string, input?: object, role?: string, actor?: string) => Promise<void>;

export function South() {
  const [board, setBoard] = useState<Board>();
  const [deskRevision, setDeskRevision] = useState(0);
  const [busy, setBusy] = useState(false);
  const [reason, setReason] = useState("");
  const [error, setError] = useState("");
  const run: Run = async (path, input = {}, role = "operator", actor = "") => {
    // A refresh or mutation invalidates even an in-flight comparison at the same clock time.
    setDeskRevision(revision => revision + 1);
    setBusy(true);
    setError("");
    try {
      if (path) await request("/api/south/" + path, input, { "X-Pilot-Role": role, "X-Pilot-Actor": actor });
      setBoard(await request<Board>("/api/south"));
    } catch (e) { setError(errorMessage(e)); }
    finally { setBusy(false); }
  };
  useEffect(() => { void run(); }, []);
  const s = board?.state;
  const manual = board?.rows?.find(row => row.reference === "RG-S-201");
  return <main className="workspace dispatch">
    {error && <p role="alert" className="text-bad">{error}</p>}
    {board && !board.enabled && <p>Start a fresh rehearsal with <code>npm run south</code>.</p>}
    <fieldset disabled={busy} style={{ border: 0, padding: 0, minWidth: 0, display: "grid", gap: 16 }}>
      {s && !s.ready && <section className="panel">
        <h2>Is the first technician already travelling?</h2>
        <p>Rehearse North dispatch and correction. Confirm RG-S-201 while South is manual.</p>
        <div className="actions">
          <button className="primary" onClick={() => run("prepare", {}, "supervisor")}>Prepare rehearsal</button>
          <button onClick={() => run("quick", {}, "supervisor")}>Open prepared incident</button>
        </div>
        <p>The shortcut simulates the supervisor's approval, activates South and withholds Ari's departure notice.</p>
      </section>}
      {s?.ready && <section className="panel panel-heading">
        <strong>North {board?.north?.matched}/{board?.north?.expected} · RG-S-201 {manual?.booking === "Confirmed" &&
          manual.state === "Manual" && manual.jobId == null ? "manual" : "needs review"}</strong>
        <button onClick={() => run()}>Refresh desk</button>
      </section>}
      {s?.ready && <details className="panel" open={!s.jobs.length}>
        <summary>Shadow check | South · {s.previews.length} previews</summary>
        <p>Compare the dispatcher's codes with the supervisor's independent log.</p>
        <div className="actions">
          <button onClick={() => run("preview", { name: "Swapped" })}>Test swapped codes</button>
          <button onClick={() => run("preview", { name: "Standard" })}>Test corrected codes</button>
          {s.active && <button onClick={() => run("preview", { name: "Extended" })}>Preview TRAVEL correction</button>}
        </div>
        {s.candidate && <>
          <h3>{s.candidate.contract} · {s.candidate.passed ? "Examples passed" : "Mapping blocked"}</h3>
          <table aria-label="Supervisor log"><thead><tr><th>Code</th><th>Expected</th><th>Proposed</th><th>Impact</th></tr></thead>
            <tbody>{s.candidate.rows.map(r => <tr key={r.code} className={r.expected !== r.proposed ? "failed-row" : ""}>
              <th>{r.code}</th><td>{r.expected}</td><td>{r.proposed}</td><td>{r.impact}</td>
            </tr>)}</tbody>
          </table>
          {s.candidate.passed && s.candidate.id !== s.active?.id && <div className="settings">
            <label>Supervisor reason<input value={reason} maxLength={160} onChange={e => setReason(e.target.value)}/></label>
            <button disabled={!reason.trim()} onClick={() => run("accept", { mapId: s.candidate!.id, depot: "South", reason }, "supervisor")}>Approve South</button>
            <button className="primary" disabled={s.signoffs.at(-1)?.review.mapId !== s.candidate.id}
              onClick={() => run("enable", { mapId: s.candidate!.id })}>Activate field pilot</button>
          </div>}
          {s.active && <p>South enabled · {s.active.name}</p>}
        </>}
      </details>}
      {s?.active && s.jobs.length === 0 && <button className="primary" onClick={() => run("launch")}>Confirm three visits</button>}
      {board && s && s.jobs.length > 0 && <FieldBoard jobs={s.jobs} rows={board.rows} now={s.seconds} enabled={s.mode === "Pilot"} run={run}/>}
      {s && s.jobs.length > 0 && <section className="panel">
        <div className="panel-heading"><h2>Field checks · {s.seconds}s elapsed</h2><strong>South · {s.mode}</strong></div>
        <p>{s.failures} consecutive failed checks. After three, a supervisor must review a healthy probe.</p>
        {s.mode === "Suspended" && <form className="settings" onSubmit={e => {
          e.preventDefault();
          void run("resume",{ reason:new FormData(e.currentTarget).get("reason") },"supervisor");
        }}>
          <label>Resume reason<input name="reason" required maxLength={180}/></label>
          <button disabled={!s.probePassed}>Resume changes</button>
        </form>}
        {s.decisions.map((d,i) => <p key={i}>{d.seconds}s · {d.actor} · {d.mode} · {d.reason}</p>)}
        <p>Check active visits at ten minutes. Dispatch alerts still use five minutes.</p>
        <div className="actions">
          {[599,1,600].map(seconds => <button key={seconds} onClick={() => run("check", { seconds, fault:"Healthy" })}>Advance {seconds}s</button>)}
          <button onClick={() => run("check",{ seconds:0, fault:"Healthy", force:true })}>Check now</button>
          <button onClick={() => run("check",{ seconds:0, fault:"Offline", force:true })}>Simulate failed check</button>
        </div>
      </section>}
      {s && s.jobs.length > 0 && <Shift key={deskRevision} mode={s.mode} run={run}/>}
    </fieldset>
    {busy && <p role="status">Checking the pilot…</p>}
  </main>;
}
