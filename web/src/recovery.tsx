import { useEffect, useRef, useState } from "react";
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
type Approval = {
  id: string;
  reference: string;
  status: "Approved" | "Queued" | "Stale";
  eventId: string | null;
  attemptId: number | null;
  attemptOutcome: "Queued" | "Applied" | "AlreadyApplied" | "Failed" | null;
  errorCode: string | null;
  traceId: string | null;
};
type ReviewedApproval = { row: ComparisonRow; approval: Approval };
type BatchItem = {
  reference: string;
  outcome: "Queued" | "Applied" | "AlreadyApplied" | "Failed" | "Duplicate" | "Conflict" | "CallbackPresent";
  reason: string | null;
  resumed: boolean;
  eventId: string | null;
  attemptId: number | null;
  traceId: string | null;
};
type Batch = {
  id: string;
  accountId: string;
  status: "Queued" | "Interrupted" | "Completed" | "NeedsInvestigation";
  traceId: string | null;
  items: BatchItem[];
};

const recoveryPath = "/api/recovery/juniper";
const batchesPath = `${recoveryPath}/batches`;
const operator = { "X-Pilot-Role": "operator" };
const batchReferences = ["JUN-301", "JUN-302", "JUN-303", "JUN-304"];

const discrepancies: Record<Discrepancy, { label: string; explanation: string }> = {
  MissingCallback: { label: "Missing callback", explanation: "The partner confirms the booking. The portal is still pending and has received no callback." },
  AlreadyConfirmed: { label: "Already confirmed", explanation: "The portal has already confirmed the booking." },
  CallbackPresent: { label: "Callback present", explanation: "The portal has received a callback. Check the support timeline for its processing outcome." },
  Conflict: { label: "Conflict", explanation: "The booking and partner snapshot disagree. Review their references and statuses." },
};

function UtcTime({ value }: { value: string }) {
  return <time dateTime={value}>{dateTime.format(new Date(value))} UTC</time>;
}

function approvalFor(row: ComparisonRow, record: ReviewedApproval | undefined) {
  if (!record) return undefined;
  const stale = record.approval.status === "Stale" || record.approval.errorCode === "STALE_REVIEW";
  return stale && row.discrepancy === "MissingCallback" && record.row.reviewToken !== row.reviewToken ? undefined : record;
}

export function CallbackRecoveryView() {
  const [comparison, setComparison] = useState<Comparison>();
  const [review, setReview] = useState<ComparisonRow>();
  const [approvals, setApprovals] = useState<Record<string, ReviewedApproval>>({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const reviewHeading = useRef<HTMLHeadingElement>(null);
  const approval = review && approvalFor(review, approvals[review.reference])?.approval;

  useEffect(() => {
    if (review) reviewHeading.current?.focus();
  }, [review]);

  async function run(action: () => Promise<void>) {
    setBusy(true);
    setError("");
    try {
      await action();
    } catch (reason) {
      setError(errorMessage(reason));
    } finally {
      setBusy(false);
    }
  }

  async function loadComparison() {
    setComparison(await request<Comparison>(`${recoveryPath}/comparison`));
  }

  function compare() {
    setReview(undefined);
    setComparison(undefined);
    return run(loadComparison);
  }

  function storeApproval(row: ComparisonRow, result: Approval) {
    setApprovals(current => ({ ...current, [row.reference]: { row, approval: result } }));
  }

  function approve(row: ComparisonRow) {
    return run(async () => {
      const { reference, reviewToken } = row;
      storeApproval(row, await request<Approval>(`${recoveryPath}/approvals`, { reference, reviewToken }, operator));
    });
  }

  function refreshApproval(row: ComparisonRow, id: string, updateComparison: boolean) {
    return run(async () => {
      const latest = await request<Approval>(`${recoveryPath}/approvals/${id}`);
      storeApproval(row, latest);
      if (updateComparison && latest.attemptOutcome && latest.attemptOutcome !== "Queued") await loadComparison();
    });
  }

  function apply(row: ComparisonRow, id: string) {
    return run(async () => {
      const path = `${recoveryPath}/approvals/${id}`;
      try {
        storeApproval(row, await request<Approval>(`${path}/apply`, {}, operator));
      } catch (reason) {
        const latest = await request<Approval>(path).catch(() => undefined);
        if (latest) storeApproval(row, latest);
        throw reason;
      }
    });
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
      {busy && !review && <p className="feedback" role="status">Comparing bookings…</p>}
      {error && !review && <p className="feedback text-bad" role="alert">{error}</p>}
      {comparison && (comparison.rows.length === 0 ? <p className="feedback" role="status">No bookings to compare.</p> :
        <div className="table-wrap comparison-results"><table aria-labelledby="comparison-title">
          <thead><tr>
            <th scope="col">Booking</th><th scope="col">Portal</th><th scope="col">Partner snapshot</th>
            <th scope="col">Portal activity</th><th scope="col">Discrepancy</th>
          </tr></thead>
          <tbody>{comparison.rows.map(row => {
            const discrepancy = discrepancies[row.discrepancy];
            const existing = approvalFor(row, approvals[row.reference]);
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
                {(row.discrepancy === "MissingCallback" || existing) && <button disabled={busy} onClick={() => {
                  setError("");
                  setReview(existing?.row ?? row);
                }}>{existing ? "View approval" : "Review recovery"}</button>}
              </td>
            </tr>;
          })}</tbody>
        </table></div>)}
    </section>
    {review && <section className="panel recovery-review" aria-labelledby="review-title">
      <h2 id="review-title" ref={reviewHeading} tabIndex={-1}>Recovery review for {review.reference}</h2>
      <dl className="incident-details summary-details">
        <div><dt>Portal at review</dt><dd>{review.portalStatus}</dd></div>
        <div><dt>Partner at review</dt><dd>{review.partnerStatus} · <code>{review.partnerReference}</code></dd></div>
        <div><dt>Reviewed snapshot</dt><dd>v{review.snapshotVersion} · <UtcTime value={review.observedAt} /></dd></div>
        <div><dt>Callbacks at review</dt><dd>{review.callbackCount}</dd></div>
      </dl>
      {!approval ? <p className="small">Approve the reviewed evidence before asking the worker to apply the repair.</p> :
        <dl className="incident-details">
          <div><dt>Approval status</dt><dd><span className={`status ${approval.status === "Stale" ? "bad" : ""}`}>{approval.status}</span></dd></div>
          <div><dt>Approval ID</dt><dd><code>{approval.id}</code></dd></div>
          {approval.eventId && <div><dt>Event ID</dt><dd><code>{approval.eventId}</code></dd></div>}
          {approval.attemptId !== null && <div><dt>Processing attempt</dt><dd>#{approval.attemptId}</dd></div>}
          {approval.attemptOutcome && <div><dt>Attempt outcome</dt><dd>{approval.attemptOutcome === "AlreadyApplied" ? "Already applied" : approval.attemptOutcome}</dd></div>}
          {approval.errorCode && <div><dt>Error code</dt><dd><code>{approval.errorCode}</code></dd></div>}
          {approval.traceId && <div><dt>Trace ID</dt><dd><code>{approval.traceId}</code></dd></div>}
        </dl>}
      <div className="actions">
        {!approval && <button disabled={busy} className="primary" onClick={() => void approve(review)}>Approve repair</button>}
        {approval?.status === "Approved" && <button disabled={busy} className="primary" onClick={() => void apply(review, approval.id)}>
          Apply approved repair
        </button>}
        {approval && <button disabled={busy} onClick={() => void refreshApproval(review, approval.id, approval.status === "Queued")}>Refresh approval</button>}
      </div>
      {error && <p className="feedback text-bad" role="alert">{error}</p>}
    </section>}
    <RecoveryBatch rows={comparison?.rows} />
  </main>;
}

function RecoveryBatch({ rows }: { rows: ComparisonRow[] | undefined }) {
  const [review, setReview] = useState<ComparisonRow[]>();
  const [batch, setBatch] = useState<Batch>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const candidates = batchReferences.map(reference => rows?.find(row => row.reference === reference)).filter(row => row !== undefined);

  async function run(action: () => Promise<void>) {
    setBusy(true);
    setError("");
    try {
      await action();
    } catch (reason) {
      setError(errorMessage(reason));
    } finally {
      setBusy(false);
    }
  }

  function load(path: string) {
    return run(async () => setBatch(await request<Batch>(path)));
  }

  function approve(items: ComparisonRow[]) {
    return run(async () => {
      setBatch(await request<Batch>(batchesPath, {
        items: items.map(({ reference, reviewToken }) => ({ reference, reviewToken })),
        interruptAfterFirst: true,
      }, operator));
      setReview(undefined);
    });
  }

  return <section className="panel recovery-review recovery-batch" aria-labelledby="batch-title">
    <div className="panel-heading comparison-heading">
      <h2 id="batch-title">Recovery batch</h2>
      <div className="actions">
        {candidates.length === batchReferences.length && <button disabled={busy || !!review} onClick={() => {
          setError("");
          setReview(candidates);
        }}>Review batch</button>}
        <button disabled={busy} onClick={() => void load(`${batchesPath}/latest`)}>Load last batch</button>
        {batch && <button disabled={busy} onClick={() => void load(`${batchesPath}/${batch.id}`)}>Refresh batch</button>}
      </div>
    </div>
    {review && <div className="batch-review">
      <div className="table-wrap comparison-results"><table aria-label="Batch review">
        <thead><tr>
          <th scope="col">Booking</th><th scope="col">Portal</th><th scope="col">Partner snapshot</th><th scope="col">Discrepancy</th>
        </tr></thead>
        <tbody>{review.map(row => <tr key={row.reference}>
          <th scope="row"><code>{row.reference}</code></th>
          <td>{row.portalStatus}<span className="small">Expected ref <code>{row.expectedPartnerReference}</code></span></td>
          <td>{row.partnerStatus} · <code>{row.partnerReference}</code>
            <span className="small">v{row.snapshotVersion} · <UtcTime value={row.observedAt} /></span>
          </td>
          <td>{discrepancies[row.discrepancy].label}</td>
        </tr>)}</tbody>
      </table></div>
      <p className="feedback">The worker saves a checkpoint after the first repair and resumes queued repairs when the app restarts.</p>
      <div className="actions">
        <button className="primary" disabled={busy} onClick={() => void approve(review)}>Approve batch and pause after first</button>
        <button disabled={busy} onClick={() => { setReview(undefined); setError(""); }}>Cancel batch review</button>
      </div>
    </div>}
    {error && <p className="feedback text-bad" role="alert">{error}</p>}
    {batch && <>
      <dl className="incident-details summary-details">
        <div><dt>Batch status</dt><dd><span className="status">{batch.status === "NeedsInvestigation" ? "Needs investigation" : batch.status}</span></dd></div>
        <div><dt>Batch ID</dt><dd><code>{batch.id}</code></dd></div>
        {batch.traceId && <div><dt>Batch trace ID</dt><dd><code>{batch.traceId}</code></dd></div>}
      </dl>
      <div className="table-wrap comparison-results"><table aria-label="Batch items">
        <thead><tr>
          <th scope="col">Booking</th><th scope="col">Outcome</th><th scope="col">Worker checkpoint</th>
          <th scope="col">Event and attempt</th><th scope="col">Trace ID</th>
        </tr></thead>
        <tbody>{batch.items.map(item => <tr key={item.reference}>
          <th scope="row"><code>{item.reference}</code></th>
          <td>
            <span className={`status ${item.outcome === "Applied" ? "good" : item.outcome === "Conflict" || item.outcome === "Failed" ? "bad" : ""}`}>
              {batchOutcome(item.outcome)}
            </span>
            {item.reason && <span className="small">{item.reason}</span>}
          </td>
          <td>{item.resumed ? "Resumed" : "-"}</td>
          <td>{item.eventId ? <code>{item.eventId}</code> : "-"}
            {item.attemptId !== null && <span className="small">Attempt #{item.attemptId}</span>}
          </td>
          <td>{item.traceId ? <code>{item.traceId}</code> : "-"}</td>
        </tr>)}</tbody>
      </table></div>
    </>}
  </section>;
}

function batchOutcome(outcome: BatchItem["outcome"]) {
  if (outcome === "AlreadyApplied") return "Already applied";
  if (outcome === "CallbackPresent") return "Callback present";
  return outcome;
}
