import { useEffect, useState } from "react";
import { errorMessage } from "./shared";

const units = ["harbour", "ridge", "plains"] as const;
type Unit = (typeof units)[number];
type Brief = {
  unit: Unit;
  mode: string;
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
  useEffect(() => {
    const request = new AbortController();
    void enterpriseRequest<Brief>(unit, "partner", "", undefined, request.signal).then(setBrief).catch(error => {
      if (!request.signal.aborted) setError(errorMessage(error));
    });
    return () => request.abort();
  }, [unit]);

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
