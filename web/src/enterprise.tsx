import { useEffect, useState } from "react";
import { errorMessage } from "./shared";

const units = ["harbour", "ridge", "plains"] as const;
type Unit = (typeof units)[number];
type Brief = {
  unit: Unit;
  mode: string;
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
  return <main className="workspace">
    <label>Business unit <select value={unit} onChange={event => setUnit(event.target.value as Unit)}>
      {units.map(value => <option key={value} value={value}>{value[0]?.toUpperCase()}{value.slice(1)}</option>)}
    </select></label>
    <EnterpriseDesk key={unit} unit={unit} />
  </main>;
}

function EnterpriseDesk({ unit }: { unit: Unit }) {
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
