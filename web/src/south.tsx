import { useEffect, useState } from "react";
import { request, errorMessage } from "./shared";

type State = {
  ready: boolean;
};
type Board = { enabled: boolean; state: State; north?: { matched: number; expected: number } };
export type Run = (path?: string, input?: object, role?: string) => Promise<void>;

export function South() {
  const [board, setBoard] = useState<Board>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const run: Run = async (path, input = {}, role = "operator") => {
    setBusy(true);
    setError("");
    try {
      if (path) await request("/api/south/" + path, input, { "X-Pilot-Role": role });
      setBoard(await request<Board>("/api/south"));
    } catch (e) { setError(errorMessage(e)); }
    finally { setBusy(false); }
  };
  useEffect(() => { void run(); }, []);
  const s = board?.state;
  return <main className="workspace dispatch">
    {error && <p role="alert" className="text-bad">{error}</p>}
    {board && !board.enabled && <p>Start a fresh rehearsal with <code>npm run south</code>.</p>}
    <fieldset disabled={busy} style={{ border: 0, padding: 0, minWidth: 0, display: "grid", gap: 16 }}>
      {s && !s.ready && <section className="panel">
        <h2>Is the first technician already travelling?</h2>
        <p>Rehearse North dispatch and correction. Confirm RG-S-201 while South is manual.</p>
        <button className="primary" onClick={() => run("prepare", {}, "supervisor")}>Prepare rehearsal</button>
      </section>}
      {s?.ready && <section className="panel panel-heading">
        <strong>North {board?.north?.matched}/{board?.north?.expected} · RG-S-201 manual</strong>
        <button onClick={() => run()}>Refresh desk</button>
      </section>}
    </fieldset>
    {busy && <p role="status">Checking the pilot…</p>}
  </main>;
}
