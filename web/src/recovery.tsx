import { useState } from "react";
import { dateTime, errorMessage, request } from "./shared";

type Discrepancy = "MissingCallback" | "AlreadyConfirmed" | "CallbackPresent" | "Conflict";
type ComparisonRow = {
  reference: string;
  expectedPartnerReference: string;
  portalStatus: string;
  portalConfirmedAt: string | null;
  activeRevision: number;
  partnerReference: string;
  partnerStatus: string;
  snapshotVersion: number;
  observedAt: string;
  callbackCount: number;
  confirmationCount: number;
  discrepancy: Discrepancy;
  reviewToken: string;
};
type Comparison = { accountId: string; rows: ComparisonRow[] };

const discrepancies: Record<Discrepancy, { label: string; explanation: string }> = {
  MissingCallback: { label: "Missing callback", explanation: "The partner confirms the booking. The portal is still pending and has received no callback." },
  AlreadyConfirmed: { label: "Already confirmed", explanation: "The portal has already confirmed the booking." },
  CallbackPresent: { label: "Callback present", explanation: "The portal has received a callback. Check the support timeline for its processing outcome." },
  Conflict: { label: "Conflict", explanation: "The booking and partner snapshot disagree. Review their references and statuses." },
};

function UtcTime({ value }: { value: string }) {
  return <time dateTime={value}>{dateTime.format(new Date(value))} UTC</time>;
}

export function CallbackRecoveryView() {
  const [comparison, setComparison] = useState<Comparison>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  async function compare() {
    setBusy(true);
    setError("");
    setComparison(undefined);
    try {
      setComparison(await request<Comparison>("/api/recovery/juniper/comparison"));
    } catch (reason) {
      setError(errorMessage(reason));
    } finally {
      setBusy(false);
    }
  }

  return <main className="workspace">
    <section className="panel" aria-labelledby="comparison-title">
      <div className="panel-heading comparison-heading">
        <div>
          <h2 id="comparison-title">Booking comparison</h2>
          <p className="small">Compare portal bookings with the partner snapshot for Juniper Field Services.</p>
        </div>
        <button className="primary" disabled={busy} onClick={() => void compare()}>Compare bookings</button>
      </div>
      {busy && <p className="feedback" role="status">Comparing bookings…</p>}
      {error && <p className="feedback text-bad" role="alert">{error}</p>}
      {comparison && (comparison.rows.length === 0 ? <p className="feedback" role="status">No bookings to compare.</p> :
        <div className="table-wrap comparison-results"><table aria-labelledby="comparison-title">
          <thead><tr>
            <th scope="col">Booking</th><th scope="col">Portal</th><th scope="col">Partner snapshot</th>
            <th scope="col">Portal activity</th><th scope="col">Discrepancy</th>
          </tr></thead>
          <tbody>{comparison.rows.map(row => {
            const discrepancy = discrepancies[row.discrepancy];
            return <tr key={row.reference}>
              <th scope="row"><code>{row.reference}</code></th>
              <td>
                <span className={`status ${row.portalStatus === "Confirmed" ? "good" : ""}`}>{row.portalStatus}</span>
                {row.portalConfirmedAt && <span className="small"><UtcTime value={row.portalConfirmedAt} /></span>}
                <span className="small">Active rule r{row.activeRevision}</span>
                <span className="small">Expected partner ref <code>{row.expectedPartnerReference}</code></span>
              </td>
              <td>
                <span className={`status ${row.partnerStatus === "Confirmed" ? "good" : ""}`}>{row.partnerStatus}</span>
                <span className="small"><code>{row.partnerReference}</code></span>
                <span className="small">Snapshot v{row.snapshotVersion} · <UtcTime value={row.observedAt} /></span>
              </td>
              <td>
                <span>{row.callbackCount} {row.callbackCount === 1 ? "callback" : "callbacks"}</span>
                <span className="small">{row.confirmationCount} {row.confirmationCount === 1 ? "confirmation" : "confirmations"}</span>
              </td>
              <td>
                <span className={`status ${row.discrepancy === "MissingCallback" || row.discrepancy === "Conflict" ? "bad" : ""}`}>
                  {discrepancy.label}
                </span>
                <span className="small">{discrepancy.explanation}</span>
              </td>
            </tr>;
          })}</tbody>
        </table></div>)}
    </section>
  </main>;
}
