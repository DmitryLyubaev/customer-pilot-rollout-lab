import { useEffect, useState, type FormEvent } from "react";
import { createRoot } from "react-dom/client";
import { BookingStatusView, SupportTimelineView } from "./booking-incident";
import { CallbackRecoveryView } from "./recovery";
import { dateTime, errorMessage, request } from "./shared";
import { DispatchView } from "./dispatch";
import { South } from "./south";
import { BillingView } from "./billing";
import { EngagementView } from "./engagement";
import { EnterpriseView } from "./enterprise";
import "./style.css";

type TimeBasis = "UTC" | "Local";
type Candidate = { id: number; basis: TimeBasis; cutoff: string };
type Account = { id: string; name: string; timeZone: string; activeRevision: number };
type AcceptanceCase = { label: string; requestedAt: string; bookingDate: string; expectedEligible: boolean };
type AcceptanceRun = {
  id: number;
  revisionId: number;
  passed: boolean;
  results: { label: string; actualEligible: boolean; passed: boolean }[];
};
type RolloutEvent = {
  id: number;
  action: "Activate" | "Rollback";
  fromRevision: number;
  toRevision: number;
  acceptanceRunId: number | null;
  recordedAt: string;
};
type RolloutState = {
  candidate: Candidate;
  latestRun: AcceptanceRun | null;
  accounts: Account[];
  history: RolloutEvent[];
  cases: AcceptanceCase[];
};
type BookingResult = {
  eligible: boolean;
  revisionId: number;
  localRequestTime: string;
  timeZone: string;
};

const decision = (eligible: boolean) => eligible ? "Eligible" : "Closed";

const views = [
  { hash: "#enterprise", link: "Enterprise pilot", title: "Kestrel Review Services", subtitle: "Synthetic three-unit rehearsal", View: EnterpriseView },
  { hash: "#rollout", link: "Pilot rollout", title: "Same-day booking cutoff", subtitle: "Pilot rollout for Juniper Field Services", View: RolloutView },
  { hash: "#booking", link: "Booking status", title: "Booking status", subtitle: "Customer view", View: BookingStatusView },
  { hash: "#support", link: "Support timeline", title: "Support timeline", subtitle: "Local demo operator", View: SupportTimelineView },
  { hash: "#recovery", link: "Callback recovery", title: "Callback recovery", subtitle: "Juniper Field Services", View: CallbackRecoveryView },
  { hash: "#dispatch", link: "Dispatch pilot", title: "Rivergum Mobile Repairs", subtitle: "Brisbane dispatch pilot · Local simulation", View: DispatchView },
  { hash: "#south", link: "South field pilot", title: "South field desk", subtitle: "Rivergum Mobile Repairs · Rehearsal", View: South },
  { hash: "#billing", link: "Billing pilot", title: "Rivergum finance desk", subtitle: "Synthetic billing rehearsal", View: BillingView },
  { hash: "#review", link: "Engagement review", title: "Wattle Ledger review workspace", subtitle: "Fictional engagement pilot · Local rehearsal", View: EngagementView },
];

function currentView() {
  return views.find(view => view.hash === (window.location.hash || "#rollout")) ?? views[1]!;
}

function App() {
  const [view, setView] = useState(currentView);
  const { View } = view;
  const [version, setVersion] = useState("");
  useEffect(() => {
    void request<{ version: string }>("/api/version").then(result => setVersion(result.version)).catch(() => setVersion(""));
  }, []);

  useEffect(() => {
    function onHashChange() {
      setView(currentView());
    }
    window.addEventListener("hashchange", onHashChange);
    onHashChange();
    return () => window.removeEventListener("hashchange", onHashChange);
  }, []);

  return <>
    <header className="masthead">
      <div className="workspace header-content">
        <span className="brand">Fieldwork</span>
        {version && <span aria-label="Product version"> v{version}</span>}
        <div className="title">
          <h1>{view.title}</h1>
          <p>{view.subtitle}</p>
        </div>
      </div>
    </header>
    <nav className="view-navigation" aria-label="Lab views">
      <div className="workspace">
        {views.map(item => <a key={item.hash} href={item.hash} aria-current={view === item ? "page" : undefined}>{item.link}</a>)}
      </div>
    </nav>
    <View />
  </>;
}

function RolloutView() {
  const [state, setState] = useState<RolloutState>();
  const [basis, setBasis] = useState<TimeBasis>("UTC");
  const [cutoff, setCutoff] = useState("14:00");
  const [caseIndex, setCaseIndex] = useState(1);
  const [verified, setVerified] = useState<{ account: Account; result: BookingResult }[]>([]);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState("");
  const [error, setError] = useState("");

  function setRollout(next: RolloutState) {
    setState(next);
    setBasis(next.candidate.basis);
    setCutoff(next.candidate.cutoff);
  }

  useEffect(() => {
    void request<RolloutState>("/api/rollout").then(setRollout).catch(reason => setError(errorMessage(reason)));
  }, []);

  async function run(action: () => Promise<void>) {
    setBusy(true);
    setError("");
    setMessage("");
    try {
      await action();
    } catch (reason) {
      setError(errorMessage(reason));
    } finally {
      setBusy(false);
    }
  }

  function mutate(path: string, body: object, confirmation: string, clearsVerification = false) {
    return run(async () => {
      await request(`/api/rollout/${path}`, body);
      if (clearsVerification) setVerified([]);
      setRollout(await request<RolloutState>("/api/rollout"));
      setMessage(confirmation);
    });
  }

  if (!state) return <main className="workspace">{error ? <p role="alert">{error}</p> : <p>Loading rollout…</p>}</main>;

  const { candidate, latestRun, accounts, history, cases } = state;
  const selectedCase = cases[caseIndex];
  const juniper = accounts.find(account => account.id === "juniper");
  const lastEvent = history[0];
  const dirty = candidate.basis !== basis || candidate.cutoff !== cutoff;

  function save(event: FormEvent) {
    event.preventDefault();
    void mutate("candidate", { currentRevisionId: candidate.id, basis, cutoff }, "New candidate saved.");
  }

  function verify() {
    if (!selectedCase) return;
    void run(async () => {
      const results = await Promise.all(accounts.map(async account => ({
        account,
        result: await request<BookingResult>("/api/booking-eligibility", {
          accountId: account.id, requestedAt: selectedCase.requestedAt, bookingDate: selectedCase.bookingDate,
        }),
      })));
      setVerified(results);
    });
  }

  return <main className="workspace">
      <section className="brief" aria-labelledby="brief-title">
        <div>
          <h2 id="brief-title">Pilot brief</h2>
          <p>Juniper accepts same-day requests until 2:00 pm Sydney time. Later dates and Cedar’s booking rule stay as before.</p>
        </div>
        <div className="boundary"><span>1:59 pm</span><strong>Eligible</strong></div>
        <div className="boundary"><span>2:00 pm</span><strong>Closed</strong></div>
      </section>

      <div className="grid">
        <section className="panel candidate" aria-labelledby="candidate-title">
          <div className="panel-heading">
            <h2 id="candidate-title">Candidate revision</h2>
            <span className="revision" data-testid="candidate-revision">r{candidate.id}</span>
          </div>
          <form onSubmit={save} className="settings">
            <label>Time basis
              <select value={basis} onChange={event => setBasis(event.target.value === "Local" ? "Local" : "UTC")} disabled={busy}>
                <option value="UTC">UTC</option>
                <option value="Local">Account local time</option>
              </select>
            </label>
            <label>Cutoff
              <input type="time" value={cutoff} onChange={event => setCutoff(event.target.value)} required disabled={busy} />
            </label>
            <button type="submit" disabled={busy || !dirty}>Save new revision</button>
          </form>
          <div className="panel-heading results-heading">
            <h3>Acceptance results</h3>
            <span className={`status ${latestRun ? latestRun.passed ? "good" : "bad" : ""}`} data-testid="acceptance-state">
              {latestRun ? latestRun.passed ? "Passed" : "Failed" : "Not tested"}
            </span>
          </div>
          <div className="table-wrap"><table aria-label="Acceptance results">
            <thead><tr><th scope="col">Case</th><th scope="col">Expected</th><th scope="col">Actual</th><th scope="col">Result</th></tr></thead>
            <tbody>
              {cases.map((scenario, index) => {
                const result = latestRun?.results[index];
                return <tr key={scenario.label} className={result && !result.passed ? "failed-row" : undefined}>
                  <td>{scenario.label}</td><td>{decision(scenario.expectedEligible)}</td>
                  <td>{result ? decision(result.actualEligible) : "Pending"}</td>
                  <td className={result ? result.passed ? "text-good" : "text-bad" : undefined}>
                    {result ? result.passed ? "Pass" : "Fail" : "Pending"}
                  </td>
                </tr>;
              })}
            </tbody>
          </table></div>
          <div className="actions">
            <button disabled={busy || dirty} onClick={() => void mutate("uat", { revisionId: candidate.id }, "Acceptance run recorded.")}>
              Run acceptance
            </button>
            <button className="primary" disabled={busy || dirty || !latestRun?.passed || juniper?.activeRevision === candidate.id}
              onClick={() => {
                if (latestRun) void mutate("activate", { revisionId: candidate.id, acceptanceRunId: latestRun.id },
                  `r${candidate.id} activated for Juniper.`, true);
              }}>Activate for Juniper</button>
          </div>
          {error && <p className="feedback text-bad" role="alert">{error}</p>}
          {message && <p className="feedback text-good" role="status">{message}</p>}
        </section>

        <section className="panel" aria-labelledby="active-title">
          <h2 id="active-title">Active rules</h2>
          <div className="table-wrap"><table aria-label="Active rules">
            <thead><tr><th scope="col">Account</th><th scope="col">Revision</th></tr></thead>
            <tbody>{accounts.map(account => <tr key={account.id}><td>
              {account.name}<span className="small">{account.timeZone}</span>
            </td><td><span className="revision">r{account.activeRevision}</span></td></tr>)}</tbody>
          </table></div>
          <div className="verify">
            <h3>Verify booking eligibility</h3>
            <label>Simulated request
              <select value={caseIndex} disabled={busy} onChange={event => { setCaseIndex(Number(event.target.value)); setVerified([]); }}>
                {cases.map((scenario, index) => <option key={scenario.label} value={index}>{scenario.label}</option>)}
              </select>
            </label>
            <button disabled={busy || !selectedCase} onClick={verify}>Check both accounts</button>
            {verified.length > 0 && <div className="table-wrap"><table aria-label="Booking verification">
              <thead><tr><th scope="col">Account</th><th scope="col">Result</th></tr></thead>
              <tbody>{verified.map(({ account, result }) => <tr key={account.id}>
                <td>{account.name}<span className="small">{result.localRequestTime.slice(11, 16)} local · r{result.revisionId}</span></td>
                <td className={result.eligible ? "text-good" : "text-bad"}>{decision(result.eligible)}</td>
              </tr>)}</tbody>
            </table></div>}
          </div>
        </section>
      </div>

      <section className="panel history" aria-labelledby="history-title">
        <div className="panel-heading">
          <h2 id="history-title">Rollout history</h2>
          <button disabled={busy || lastEvent?.action !== "Activate" || !juniper} onClick={() => {
            if (lastEvent && juniper) void mutate("rollback", { activationId: lastEvent.id, activeRevisionId: juniper.activeRevision },
              `Juniper restored to r${lastEvent.fromRevision}.`, true);
          }}>Roll back Juniper</button>
        </div>
        <div className="table-wrap"><table aria-label="Rollout history">
          <thead><tr><th scope="col">Action</th><th scope="col">Revision change</th><th scope="col">When (UTC)</th></tr></thead>
          <tbody>{history.length === 0 ? <tr><td colSpan={3}><span className="small">No rollout changes yet.</span></td></tr> :
            history.map(item => <tr key={item.id}>
              <td>{item.action}{item.acceptanceRunId && <span className="small">Acceptance run {item.acceptanceRunId}</span>}</td>
              <td>r{item.fromRevision} → r{item.toRevision}</td>
              <td><time dateTime={item.recordedAt}>{dateTime.format(new Date(item.recordedAt))}</time></td>
            </tr>)}</tbody>
        </table></div>
      </section>
  </main>;
}

createRoot(document.getElementById("root")!).render(<App />);
