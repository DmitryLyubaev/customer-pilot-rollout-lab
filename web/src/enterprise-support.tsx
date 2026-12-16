import { useState } from "react";
import { enterpriseRequest } from "./enterprise";
import { errorMessage } from "./shared";

type IntakeDraft = {
  unit?: string;
  reference?: string;
  symptom: string;
  urgency: string;
  clarification: string[];
};

export function EnterpriseSupport({unit}: {unit: string}) {
  const [report,setReport] = useState("");
  const [draft,setDraft] = useState<IntakeDraft>();
  const [error,setError] = useState("");
  const [busy,setBusy] = useState(false);

  async function read() {
    setBusy(true);
    setError("");
    setDraft(undefined);
    try {
      setDraft(await enterpriseRequest<IntakeDraft>(unit,"partner","/intake",{report}));
    } catch (error) {
      setError(errorMessage(error));
    } finally {
      setBusy(false);
    }
  }

  return <section className="eng-card">
    <h2>Support intake</h2>
    <label>Synthetic incident report <textarea value={report} onChange={event=>{setReport(event.target.value);setDraft(undefined);}}
      maxLength={500} rows={4} placeholder="Urgent: Harbour KR-042 has an unverified receipt." /></label>
    <button disabled={busy || !report.trim()} onClick={()=>void read()}>Draft incident intake</button>
    {error && <p role="alert">{error}</p>}
    {draft && <div role="status">
      {draft.clarification.length ? <ul>{draft.clarification.map(question=><li key={question}>{question}</li>)}</ul> : <>
        <p>{draft.unit} · {draft.reference} · {draft.urgency}</p>
        <p>{draft.symptom}</p>
      </>}
    </div>}
  </section>;
}
