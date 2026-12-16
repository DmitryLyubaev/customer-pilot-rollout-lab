import { useEffect, useRef, useState } from "react";
import { errorMessage } from "./shared";
import { EnterpriseReview } from "./engagement";
import { EnterpriseSupport } from "./enterprise-support";
import { EnterpriseOperations } from "./enterprise-operations";
import { EnterpriseAdoption } from "./enterprise-adoption";

const units = ["harbour", "ridge", "plains"] as const;
type Unit = (typeof units)[number];
type SourceMapping = {
  revision: number; idColumn: string; amountColumn: string; datePattern: string;
  owners: { code: string; value: string }[]; statuses: { code: string; value: string }[];
};
type MappedPreview = { input: number; accepted: number; repeated: number;
  rows: { id: string; source: string; cents: number; owner: string; due: string; status: string }[];
  holds: { source: string; code: string; reason: string }[] };
type Brief = {
  unit: Unit;
  mode: string;
  mapping: SourceMapping;
  sourceRevision: number;
  checkpoint?: { id: string; status: string; sourceRevision: number };
  pendingReconciliation: boolean;
  acceptance?: { id: string; passed: boolean };
  decision: { outcome: string; candidate: string; actor?: string; reason: string;
    checks: { id: string; expected: string; actual: string }[] };
  readinessCurrent: boolean;
  comparisonCurrent: boolean;
  comparison?: { legacyCents: number; candidateCents: number; reconciled: boolean;
    rows: { source: string; kind: string; legacyCents: number | null; candidateCents: number | null; legacyDecision: string; candidateDecision: string }[] };
  readiness?: { ready: boolean; inputRevision: number; mappingRevision: number; policyRevision: number;
    issues: { code: string; source?: string; owner: string; correction: string; blocking: boolean }[] };
  policy: { revision: number; deadlineMinutes: number; cashReviewer: string; bankNeedsFee: boolean };
  discovery: {
    owner: string;
    volume: number;
    workflow: string;
    exceptionPolicy: string;
    successMeasures: string[];
    requirements: { id: string; need: string; acceptance: string }[];
    decisions: { id: string; question: string; critical: boolean; resolution?: string }[];
  };
};

export async function enterpriseRequest<T>(unit: string, role: string, path = "", body?: object, signal?: AbortSignal): Promise<T> {
  const endpoint = "/review-gateway/enterprise/" + encodeURIComponent(unit) + path;
  const response = await fetch(endpoint, {
    method: body ? "POST" : "GET", body: body ? JSON.stringify(body) : undefined, signal,
    headers: { "X-Review-Actor": unit + "-" + role, ...(body ? { "Content-Type": "application/json" } : {}) },
    cache: "no-store",
  });
  if (!response.ok) {
    const detail = await response.json().catch(() => null);
    throw new Error(detail?.error ?? "Start the enterprise demo to open the workspace.");
  }
  return response.json();
}

export function EnterpriseView() {
  const [unit, setUnit] = useState<Unit>("harbour");
  const [view, setView] = useState<"onboarding" | "review" | "support" | "operations" | "adoption">("onboarding");
  const [initialReport,setInitialReport]=useState("");
  const [focusMapping,setFocusMapping]=useState(false);
  return <main className="workspace">
    <label>Business unit <select value={unit} onChange={event => {setInitialReport("");setFocusMapping(false);setUnit(event.target.value as Unit);}}>
      {units.map(value => <option key={value} value={value}>{value[0]?.toUpperCase()}{value.slice(1)}</option>)}
    </select></label>
    <button aria-pressed={view==="onboarding"} onClick={() => {setFocusMapping(false);setView("onboarding");}}>Onboarding</button>
    <button aria-pressed={view==="review"} onClick={() => setView("review")}>Review queue</button>
    <button aria-pressed={view==="support"} onClick={() => {setInitialReport("");setView("support");}}>Investigate a case</button>
    <button aria-pressed={view==="operations"} onClick={() => setView("operations")}>Operations</button>
    <button aria-pressed={view==="adoption"} onClick={() => setView("adoption")}>Adoption</button>
    {view==="adoption" ? <EnterpriseAdoption key={unit} unit={unit} follow={guide=>{
      setFocusMapping(guide.kind==="mapping");
      if(guide.destination==="support") setInitialReport(unit+" "+guide.reference+" unverified receipt "+guide.operation);
      setView(guide.destination);
    }} /> : view==="operations" ? <EnterpriseOperations key={unit} unit={unit} investigate={reference=>{
      setInitialReport(unit+" "+reference+" needs a workflow check.");
      setView("support");
    }} /> : view==="support" ? <EnterpriseSupport key={unit+initialReport} unit={unit} initialReport={initialReport} /> : view==="review" ?
      <EnterpriseReview key={unit} unit={unit} /> : <EnterpriseDesk key={unit} unit={unit} focusMapping={focusMapping} />}
  </main>;
}

function EnterpriseDesk({ unit, focusMapping }: { unit: Unit; focusMapping:boolean }) {
  const [brief, setBrief] = useState<Brief>();
  const [error, setError] = useState("");
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [policyPreview, setPolicyPreview] = useState<Brief["policy"]>();
  const [deadline, setDeadline] = useState(40);
  const [reviewer, setReviewer] = useState("lee");
  const [feeEvidence, setFeeEvidence] = useState(true);
  useEffect(() => {
    const request = new AbortController();
    void enterpriseRequest<Brief>(unit, "partner", "", undefined, request.signal).then(setBrief).catch(error => {
      if (!request.signal.aborted) setError(errorMessage(error));
    });
    return () => request.abort();
  }, [unit]);

  async function changePolicy(preview: boolean) {
    if (!brief) return;
    setBusy(true);
    setError("");
    try {
      const policy = await enterpriseRequest<Brief["policy"]>(unit, "partner", "/policy", {
        revision: brief.policy.revision, deadlineMinutes: deadline, cashReviewer: reviewer, bankNeedsFee: feeEvidence, preview,
      });
      setPolicyPreview(preview ? policy : undefined);
      if (!preview) setBrief(await enterpriseRequest<Brief>(unit, "partner"));
    } catch (error) {
      setError(errorMessage(error));
    } finally {
      setBusy(false);
    }
  }

  async function resolve(id: string) {
    setBusy(true);
    setError("");
    try {
      await enterpriseRequest(unit, "partner", "/discovery", { decision: id, reason });
      setBrief(await enterpriseRequest<Brief>(unit, "partner"));
    } catch (error) {
      setError(errorMessage(error));
    } finally {
      setBusy(false);
    }
  }

  return <section className="section">
    <h2>Discovery and cutover</h2>
    {error && <p role="alert">{error}</p>}
    {!brief && !error && <p role="status">Loading unit.</p>}
    {brief && <>
      <p>{brief.mode} workflow · Simulated partner · Local environment</p>
      <details>
        <summary>Unit policy revision {brief.policy.revision}</summary>
        <p>Cash reviewer {brief.policy.cashReviewer} · Deadline {brief.policy.deadlineMinutes} minutes · Evidence {brief.policy.bankNeedsFee ? "B and F" : "B"}</p>
        <label>Deadline minutes <input type="number" min={5} max={1440} value={deadline} onChange={event => setDeadline(Number(event.target.value))} /></label>
        <label>Cash reviewer <select value={reviewer} onChange={event => setReviewer(event.target.value)}>
          <option value="sam">Sam</option><option value="lee">Lee</option>
        </select></label>
        <label><input type="checkbox" checked={feeEvidence} onChange={event => setFeeEvidence(event.target.checked)} /> Require fee schedule for cash review</label>
        <button disabled={busy} onClick={() => void changePolicy(true)}>Preview unit policy</button>
        <button disabled={busy} onClick={() => void changePolicy(false)}>Apply unit policy</button>
        {policyPreview && <p role="status">Proposed revision {policyPreview.revision} · Reviewer {policyPreview.cashReviewer} · {policyPreview.deadlineMinutes} minutes · Evidence {policyPreview.bankNeedsFee ? "B and F" : "B"}</p>}
      </details>
      <MappingPanel unit={unit} mapping={brief.mapping} focused={focusMapping} onSaved={() => enterpriseRequest<Brief>(unit, "partner").then(setBrief)} />
      <CutoverPanel unit={unit} brief={brief} onChanged={() => enterpriseRequest<Brief>(unit, "partner").then(setBrief)} />
      <p>{brief.discovery.owner} · {brief.discovery.volume} synthetic source rows</p>
      <p>{brief.discovery.workflow}. {brief.discovery.exceptionPolicy}.</p>
      <ul>{brief.discovery.successMeasures.map(measure => <li key={measure}>{measure}</li>)}</ul>
      <table><caption>Discovery requirements</caption><thead><tr><th scope="col">Requirement</th><th scope="col">Acceptance case</th></tr></thead>
        <tbody>{brief.discovery.requirements.map(item => <tr key={item.id}><th scope="row">{item.need}</th><td>{item.acceptance}</td></tr>)}</tbody>
      </table>
      <label>Discovery decision reason <input value={reason} onChange={event => setReason(event.target.value)} maxLength={160} /></label>
      {brief.discovery.decisions.map(decision => <div key={decision.id}>
        <p>{decision.question} {decision.resolution ?? (decision.critical ? "Cutover hold" : "Open decision")}</p>
        {decision.resolution == null && <button disabled={busy || !reason.trim()} onClick={() => void resolve(decision.id)}>Record discovery decision</button>}
      </div>)}
    </>}
  </section>;
}

function CutoverPanel({unit, brief, onChanged}: {unit: Unit; brief: Brief; onChanged: () => Promise<void>}) {
  const [busy, setBusy] = useState(false);
  const [source, setSource] = useState(unit === "ridge" ? "KS-042" : "KS-052");
  const [correction, setCorrection] = useState(unit === "ridge" ? "attach-fee" : "assign-owner");
  const [supervisorReason, setSupervisorReason] = useState("");
  const [error, setError] = useState("");
  async function act(action: string, body: object = {}, role = "partner") {
    setBusy(true);
    setError("");
    try {
      await enterpriseRequest(unit, role, "/" + action, body);
      await onChanged();
    } catch (error) {
      setError(errorMessage(error));
    } finally {
      setBusy(false);
    }
  }
  return <details>
    <summary>Cutover readiness</summary>
    <p>Source revision {brief.sourceRevision}</p>
    <button disabled={busy} onClick={() => void act("readiness")}>Check readiness</button>
    <button disabled={busy} onClick={() => void act("parallel")}>Run parallel comparison</button>
    <p role="status">Cutover decision {brief.decision.outcome} · {brief.decision.reason}</p>
    <ul>{brief.decision.checks.map(check => <li key={check.id}>{check.expected} · {check.actual}</li>)}</ul>
    <button disabled={busy} onClick={() => void act("acceptance")}>Run supervisor UAT</button>
    {brief.acceptance && <p>Supervisor UAT {brief.acceptance.passed ? "passed" : "held"}</p>}
    <label>Supervisor reason <input value={supervisorReason} onChange={event => setSupervisorReason(event.target.value)} maxLength={160} /></label>
    <button disabled={busy || !brief.acceptance?.passed || !supervisorReason.trim()}
      onClick={() => void act("supervise", { acceptance: brief.acceptance?.id, reason: supervisorReason })}>Record GO</button>
    <a download={unit + "-cutover-decision.json"} href={"data:application/json;charset=utf-8," + encodeURIComponent(JSON.stringify(brief.decision, null, 2))}>Download cutover decision</a>
    <button disabled={busy || brief.decision.outcome !== "GO"} onClick={() => void act("cutover", { action: "begin" })}>Save cutover checkpoint</button>
    {brief.checkpoint && <>
      <p role="status">Checkpoint {brief.checkpoint.status} · Source revision {brief.checkpoint.sourceRevision}</p>
      {brief.checkpoint.status === "Frozen" && <button disabled={busy} onClick={() => void act("cutover", { action: "resume", checkpoint: brief.checkpoint?.id })}>Resume cutover</button>}
      {["Frozen", "Applied"].includes(brief.checkpoint.status) && <button disabled={busy} onClick={() => void act("cutover", { action: "fallback", checkpoint: brief.checkpoint?.id })}>Fall back to legacy</button>}
    </>}
    {brief.pendingReconciliation && <button disabled={busy} onClick={() => void act("cutover", { action: "reconcile" })}>Reconcile pending source changes</button>}
    {brief.comparison && <>
      <p>{!brief.comparisonCurrent ? "Comparison expired" : brief.comparison.reconciled ? "Rows reconciled" : "Row differences hold cutover"}</p>
      <p>Matched amounts · Legacy {(brief.comparison.legacyCents / 100).toFixed(2)} AUD · Candidate {(brief.comparison.candidateCents / 100).toFixed(2)} AUD</p>
      <div className="eng-table"><table><caption>Parallel operation by source</caption><thead><tr><th scope="col">Source</th><th scope="col">Difference</th><th scope="col">Legacy</th><th scope="col">Candidate</th></tr></thead>
        <tbody>{brief.comparison.rows.map(row => <tr key={row.source + row.kind}>
          <th scope="row">{row.source}</th><td>{row.kind}</td><td>{row.legacyCents == null ? "Absent" : (row.legacyCents / 100).toFixed(2)} · {row.legacyDecision}</td>
          <td>{row.candidateCents == null ? "Absent" : (row.candidateCents / 100).toFixed(2)} · {row.candidateDecision}</td>
        </tr>)}</tbody>
      </table></div>
    </>}
    {brief.readiness && <>
      <p role="status">{!brief.readinessCurrent ? "Assessment expired" : brief.readiness.ready ? "Ready to compare" : "Hold"}</p>
      <ul>{brief.readiness.issues.map(issue => <li key={issue.code + (issue.source ?? "")}>
        {issue.blocking ? "Blocker" : "Warning"} · {issue.source ?? "Unit"} · {issue.owner} · {issue.correction}
      </li>)}</ul>
    </>}
    <label>Source ID <input value={source} onChange={event => setSource(event.target.value)} /></label>
    <label>Fixture correction <select value={correction} onChange={event => setCorrection(event.target.value)}>
      <option value="assign-owner">Assign intake owner</option>
      <option value="attach-fee">Provide fee dependency</option>
      <option value="update-amount">Update source amount</option>
      <option value="new-work">Receive new source work (KS-054)</option>
    </select></label>
    <button disabled={busy} onClick={() => void act("source", { revision: brief.sourceRevision, source, correction }, "preparer")}>Correct source row</button>
    {error && <p role="alert">{error}</p>}
  </details>;
}

function MappingPanel({ unit, mapping, onSaved, focused }: { unit: Unit; mapping: SourceMapping; onSaved: () => Promise<void>; focused:boolean }) {
  const panel=useRef<HTMLDetailsElement>(null);
  const summary=useRef<HTMLElement>(null);
  useEffect(()=>{
    if(focused && panel.current){
      panel.current.open=true;
      summary.current?.focus();
    }
  },[focused]);
  const [configured, setConfigured] = useState(mapping);
  const [source, setSource] = useState(JSON.stringify(mapping, null, 2));
  const [preview, setPreview] = useState<MappedPreview>();
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  async function run(action: "mapping" | "map-preview" | "import") {
    setBusy(true);
    setError("");
    setMessage("");
    try {
      if (action === "mapping") {
        const saved = await enterpriseRequest<SourceMapping>(unit, "partner", "/mapping", JSON.parse(source));
        setConfigured(saved);
        setSource(JSON.stringify(saved, null, 2));
        setPreview(undefined);
        await onSaved();
      } else if (action === "map-preview") {
        setPreview(await enterpriseRequest<MappedPreview>(unit, "partner", "/map-preview", JSON.parse(source)));
      } else {
        const result = await enterpriseRequest<{ created: number; unchanged: number; held: { source: string; reason: string }[] }>(unit, "preparer", "/import", {});
        if (result.held.length) setError(result.held.map(hold => hold.source + " · " + hold.reason).join(" | "));
        setMessage(result.created + " new cases · " + result.unchanged + " already present");
      }
    } catch (error) {
      setError(errorMessage(error));
    } finally {
      setBusy(false);
    }
  }

  return <details ref={panel}>
    <summary ref={summary}>Legacy mapping revision {configured.revision}</summary>
    <label>Column, date, owner and status mappings <textarea rows={8} value={source} onChange={event => setSource(event.target.value)} /></label>
    <button disabled={busy} onClick={() => void run("mapping")}>Save mapping</button>
    <button disabled={busy} onClick={() => void run("map-preview")}>Preview transformed rows</button>
    <button disabled={busy} onClick={() => void run("import")}>Import mapped cases</button>
    {message && <p role="status">{message}</p>}
    {error && <p role="alert">{error}</p>}
    {preview && <>
      <p>{preview.input} source rows · {preview.accepted} mapped · {preview.repeated} duplicate rows</p>
      {preview.holds.map(hold => <p key={hold.source + hold.code}>{hold.source} · {hold.reason}</p>)}
      <div className="eng-table"><table><caption>Transformed rows</caption><thead><tr><th scope="col">Case</th><th scope="col">Source</th><th scope="col">Owner</th><th scope="col">Amount</th><th scope="col">Due</th><th scope="col">Status</th></tr></thead>
        <tbody>{preview.rows.map(row => <tr key={row.source}><th scope="row">{row.id}</th><td>{row.source}</td><td>{row.owner}</td><td>A${(row.cents / 100).toFixed(2)}</td><td>{row.due.slice(0,10)}</td><td>{row.status}</td></tr>)}</tbody>
      </table></div>
    </>}
  </details>;
}
