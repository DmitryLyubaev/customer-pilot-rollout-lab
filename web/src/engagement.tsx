import { useEffect, useState } from "react";
import { errorMessage } from "./shared";
import { engagementRequest, type Engagement, type ImportResult, type Workspace } from "./engagement-client";
import "./engagement.css";

const team = "wattle";

export function EngagementView() {
  const [workspace,setWorkspace] = useState<Workspace>();
  const [result,setResult] = useState<ImportResult>();
  const [csv,setCsv] = useState("");
  const [owner,setOwner] = useState("");
  const [due,setDue] = useState("");
  const [blocker,setBlocker] = useState("any");
  const [selected,setSelected] = useState<string>();
  const [busy,setBusy] = useState(false);
  const [error,setError] = useState("");

  async function refresh() { setWorkspace(await engagementRequest<Workspace>(team)); }
  useEffect(() => { void refresh().catch(e => setError(errorMessage(e))); }, []);

  async function run(dryRun: boolean) {
    setError("");
    setBusy(true);
    try {
      const input = csv || (await engagementRequest<{csv:string}>(team,"/fixture")).csv;
      setResult(await engagementRequest<ImportResult>(team,"/import",{csv:input,dryRun}));
      await refresh();
    } catch (e) { setError(errorMessage(e)); }
    finally { setBusy(false); }
  }

  const selectedCase = workspace?.cases.find(row => row.id === selected);
  function openTasks(row: Engagement) { return row.tasks.filter(task => task.state !== "Approved"); }
  const rows = workspace?.cases.filter(row =>
    row.owner.toLowerCase().includes(owner.trim().toLowerCase()) &&
    (!due || row.due.slice(0,10) <= due) &&
    (blocker === "any" || (blocker === "open") === (openTasks(row).length > 0))) ?? [];

  return <main className="workspace engagement">
    {error && <p role="alert" className="eng-hold">{error}</p>}
    {selectedCase ? <section className="eng-card">
      <button onClick={() => setSelected(undefined)}>Back to queue</button>
      <h2>{selectedCase.id}</h2>
      <p>{selectedCase.owner} · Due {selectedCase.due.slice(0,10)} · Source {selectedCase.source}</p>
      <p>Spreadsheet status <strong>{selectedCase.legacyStatus}</strong>. Imported for history.</p>
      <div className="eng-grid">{selectedCase.tasks.map(task => <article key={task.id} tabIndex={-1} id={"review-task-" + task.id}>
        <h3>{task.label}</h3><p>{task.state}</p>
      </article>)}</div>
    </section> : <>
      <section className="eng-card">
        <h2>Engagement queue</h2>
        <div className="eng-controls">
          <label>Filter by owner <input value={owner} onChange={e=>setOwner(e.target.value)} /></label>
          <label>Due on or before <input type="date" value={due} onChange={e=>setDue(e.target.value)} /></label>
          <label>Filter by blocker <select value={blocker} onChange={e=>setBlocker(e.target.value)}>
            <option value="any">All engagements</option><option value="open">Open reviews</option><option value="clear">No open reviews</option>
          </select></label>
        </div>
        {workspace ? rows.length === 0 ? <p>No engagements match these filters.</p> : <div className="eng-table">
          <table><thead><tr><th>Engagement</th><th>Owner</th><th>Due</th><th>Next unresolved task</th></tr></thead><tbody>
            {rows.map(row => <tr key={row.id}><th scope="row"><button onClick={() => {
                setSelected(row.id);
                requestAnimationFrame(() => document.getElementById("review-task-" + (openTasks(row)[0]?.id ?? ""))?.focus());
              }}>Open {row.id}</button></th>
              <td>{row.owner}</td><td>{row.due.slice(0,10)}</td><td>{openTasks(row)[0]?.label ?? "No open reviews"}</td></tr>)}
          </tbody></table></div> : error ? <p>Queue unavailable.</p> : <p>Loading queue.</p>}
      </section>
      <section className="eng-card">
        <h2>Spreadsheet migration</h2>
        <label>Synthetic CSV {csv ? "(custom)" : "(default fixture)"}<textarea value={csv}
          placeholder="Leave empty to use the Wattle Ledger fixture" onChange={e=>setCsv(e.target.value)} /></label>
        <div className="eng-controls">
          <button disabled={busy} onClick={() => void run(true)}>Dry-run spreadsheet</button>
          <button disabled={busy} onClick={() => void run(false)}>Import spreadsheet</button>
        </div>
        {result && <div role="status">
          <p>{result.input} rows · {result.accepted} accepted · {result.held.length} held</p>
          <p>{result.created} {result.dryRun ? "would be new" : "new"} · {result.unchanged} already present</p>
          {result.held.map(hold => <p key={hold.row}>Row {hold.row} · {hold.source || "No source"} · {hold.reason}</p>)}
        </div>}
      </section>
    </>}
  </main>;
}
