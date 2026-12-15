import { useEffect, useState } from "react";
import { errorMessage, request } from "./shared";

type Batch = { id: string; checked: number; total: number; held: number; decision: string; evidence?: string };
const root = "/api/billing/batches";

export function BillingBatch() {
  const [batch, setBatch] = useState<Batch | null>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  useEffect(() => {
    let live = true;
    void request<{ batch: Batch | null }>(root + "/latest").then(result => { if (live) setBatch(result.batch); })
      .catch(e => { if (live) setError(errorMessage(e)); });
    return () => { live = false; };
  }, []);

  async function run(route: string) {
    setBusy(true);
    setError("");
    try { setBatch(await request<Batch>(root + route,{})); }
    catch (e) { setError(errorMessage(e)); }
    finally { setBusy(false); }
  }

  return <section className="billing-panel">
    <h2>Batch comparison</h2>
    <p>Compare an isolated fixed-seed dataset with overlapping visit IDs and known billing discrepancies.</p>
    <div className="billing-actions">
      <button disabled={busy} onClick={() => void run("")}>Start 10,000-visit comparison</button>
      {batch && <><button disabled={busy || batch.checked === batch.total}
        onClick={() => void run("/" + batch.id + "/page")}>Compare next page</button>
      <button disabled={busy || batch.checked === batch.total}
        onClick={() => void run("/" + batch.id + "/finish")}>Compare remaining pages</button></>}
    </div>
    {error && <p role="alert">{error}</p>}
    {batch && <><p>{batch.checked} / {batch.total} checked</p>
    <p className={batch.decision === "HOLD" ? "billing-held" : "billing-clear"}>{batch.held} discrepancies · {batch.decision}</p>
    {batch.evidence && <p><small>Report fingerprint {batch.evidence}</small></p>}</>}
  </section>;
}
