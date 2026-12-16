import { useEffect, useState } from "react";
import { errorMessage } from "./shared";
import { engagementRequest, type Engagement, type ImportResult, type Workspace } from "./engagement-client";
import { EngagementDetail } from "./engagement-detail";
import { PilotMeasures } from "./engagement-pilot";
import "./engagement.css";

type ReviewLayout = "baseline" | "guided";

export function EngagementView() {
  const [team,setTeam] = useState("wattle");
  const [layout,setLayout] = useState<ReviewLayout>("guided");
  return <TeamWorkspace key={team} team={team} onTeamChange={setTeam} layout={layout} onLayoutChange={setLayout} />;
}

export function EnterpriseReview({unit}: {unit:string}) {
  const [layout,setLayout] = useState<ReviewLayout>("guided");
  return <TeamWorkspace key={unit} team={unit} layout={layout} onLayoutChange={setLayout} />;
}

function TeamWorkspace({team,onTeamChange,layout,onLayoutChange}: {
  team:string;onTeamChange?:(team:string)=>void;layout:ReviewLayout;onLayoutChange:(layout:ReviewLayout)=>void;
}) {
  const Root = onTeamChange ? "main" : "section";
  const [actor,setActor] = useState(team+"-preparer");
  const [workspace,setWorkspace] = useState<Workspace>();
  const [result,setResult] = useState<ImportResult>();
  const [csv,setCsv] = useState("");
  const [owner,setOwner] = useState("");
  const [due,setDue] = useState("");
  const [blocker,setBlocker] = useState("any");
  const [selected,setSelected] = useState<string>();
  const [busy,setBusy] = useState(false);
  const [error,setError] = useState("");

  async function refresh() { setWorkspace(await engagementRequest<Workspace>(team,"",undefined,actor)); }
  useEffect(() => {
    let live=true;
    void engagementRequest<Workspace>(team,"",undefined,actor)
      .then(next=>{if (live)setWorkspace(next);})
      .catch(e=>{if (live){setWorkspace(undefined);setError(errorMessage(e));}});
    return ()=>{live=false;};
  }, [team,actor]);

  async function run(dryRun: boolean) {
    setError("");
    setBusy(true);
    try {
      const input = csv || (await engagementRequest<{csv:string}>(team,"/fixture",undefined,actor)).csv;
      setResult(await engagementRequest<ImportResult>(team,"/import",{csv:input,dryRun},actor));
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

  return <Root className="workspace engagement">
    <div className="eng-controls">
      {onTeamChange && <label>Review team <select value={team} disabled={busy} onChange={e=>onTeamChange(e.target.value)}>
        <option value="wattle">Wattle Ledger</option><option value="banksia">Banksia Ledger</option>
      </select></label>}
      <label>Simulated persona <select value={actor} disabled={busy} onChange={e=>{setActor(e.target.value);setError("");}}>
        <option value={team+"-preparer"}>Preparer</option><option value={team+"-sam"}>Reviewer Sam</option>
        <option value={team+"-lee"}>Reviewer Lee</option><option value={team+"-partner"}>Partner</option>
      </select></label>
      <label>Review layout <select value={layout} onChange={e=>onLayoutChange(e.target.value as ReviewLayout)}>
        <option value="guided">Guided</option><option value="baseline">Baseline</option>
      </select></label>
    </div>
    {error && <p role="alert" className="eng-hold">{error}</p>}
    {selectedCase && workspace ? <EngagementDetail key={team+"/"+selectedCase.id} team={team} actor={actor} row={selectedCase}
      onBack={()=>setSelected(undefined)} onRefresh={refresh} workspace={workspace} layout={layout} /> : <>
      <section className="eng-card">
        <h2>Engagement queue</h2>
        <div className="eng-controls">
          <label>Filter by owner <input value={owner} onChange={e=>setOwner(e.target.value)} /></label>
          <label>Due on or before <input type="date" value={due} onChange={e=>setDue(e.target.value)} /></label>
          <label>Filter by blocker <select value={blocker} onChange={e=>setBlocker(e.target.value)}>
            <option value="any">All engagements</option><option value="open">Open reviews</option><option value="clear">No open reviews</option>
          </select></label>
        </div>
        {workspace ? rows.length === 0 ? <p>{!onTeamChange && workspace.cases.length===0
          ? "No cases yet. Use Onboarding to preview and import your source." : "No engagements match these filters."}</p> : <div className="eng-table">
          <table><thead><tr><th>Engagement</th><th>Owner</th><th>Due</th><th>Next unresolved task</th></tr></thead><tbody>
            {rows.map(row => <tr key={row.id}><th scope="row"><button onClick={() => {
                setSelected(row.id);
                requestAnimationFrame(() => document.getElementById("review-task-" + (openTasks(row)[0]?.id ?? ""))?.focus());
              }}>Open {row.id}</button></th>
              <td>{row.owner}</td><td>{row.due.slice(0,10)}</td><td>{openTasks(row)[0]?.label ?? "No open reviews"}</td></tr>)}
          </tbody></table></div> : error ? <p>Queue unavailable.</p> : <p>Loading queue.</p>}
      </section>
      {onTeamChange && actor.endsWith("-preparer") && <section className="eng-card">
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
      </section>}
      <PilotMeasures key={team} team={team} actor={actor} />
    </>}
  </Root>;
}
