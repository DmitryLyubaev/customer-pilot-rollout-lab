import { useState } from "react";
import { enterpriseRequest } from "./enterprise";
import { errorMessage } from "./shared";

export function downloadJson(name: string, draft: object) {
  const url = URL.createObjectURL(new Blob([JSON.stringify(draft,null,2)+"\n"],{type:"application/json"}));
  const link = document.createElement("a");
  link.href=url;
  link.download=name+".json";
  link.click();
  setTimeout(()=>URL.revokeObjectURL(url),1000);
}

type IntakeDraft = {
  unit?: string;
  reference?: string;
  symptom: string;
  urgency: string;
  clarification: string[];
};

export function EnterpriseSupport({unit, initialReport = ""}: {unit: string; initialReport?:string}) {
  const [report,setReport] = useState(initialReport);
  const [draft,setDraft] = useState<IntakeDraft>();
  const [facts,setFacts] = useState<{evidence: {revision:number; mode:string; missingDependencies:string[]; receipts:unknown[]} | null; unknowns:string[];
    guidance?: {reference:string;excerpt:string}[]; lexicalBaseline?: {reference:string}[];
    drafts?: {status:string;customer:{update:string;retest:string};technical:{summary:string;reproduction:string[];expected:string;actual:string;references:string[];timeline:{action:string;at:string;actor:string}[];retest:string}};
    diagnosis?: {code:string;message:string;action:string;citations:string[];uncertain:boolean};
    proposal?: {action:string;reference:string;stamp:string;operation?:string;prerequisite:string;risk:string} | null }>();
  const [error,setError] = useState("");
  const [busy,setBusy] = useState(false);
  const [reason,setReason] = useState("");
  const [decision,setDecision] = useState("");

  async function record(outcome: "Accepted" | "Declined") {
    if (!facts?.proposal) return;
    setBusy(true);
    setError("");
    setDecision("");
    try {
      const saved=await enterpriseRequest<{decision:string;actor:string}>(unit,"partner","/remediation",
        {...facts.proposal,decision:outcome,reason});
      setDecision(saved.decision+" by "+saved.actor);
    } catch (error) {
      setError(errorMessage(error));
    } finally {
      setBusy(false);
    }
  }

  async function read(investigate = false) {
    setBusy(true);
    setError("");
    setDraft(undefined);
    setFacts(undefined);
    setDecision("");
    try {
      if (investigate) {
        const result = await enterpriseRequest<NonNullable<typeof facts> & {draft:IntakeDraft}>(unit,"partner","/investigate",{report});
        setDraft(result.draft);
        setFacts(result);
      } else setDraft(await enterpriseRequest<IntakeDraft>(unit,"partner","/intake",{report}));
    } catch (error) {
      setError(errorMessage(error));
    } finally {
      setBusy(false);
    }
  }

  return <section className="eng-card">
    <h2>Support intake</h2>
    <label>Synthetic incident report <textarea value={report} disabled={busy} onChange={event=>{setReport(event.target.value);setDraft(undefined);setFacts(undefined);}}
      maxLength={500} rows={4} placeholder="Urgent: Harbour KR-042 has an unverified receipt." /></label>
    <button disabled={busy || !report.trim()} onClick={()=>void read()}>Draft incident intake</button>
    <button disabled={busy || !report.trim()} onClick={()=>void read(true)}>Read scoped evidence</button>
    {facts?.evidence && <p>Revision {facts.evidence.revision} · {facts.evidence.mode} · {facts.evidence.receipts.length} receipts ·
      Missing {facts.evidence.missingDependencies.join(", ") || "none"}</p>}
    {facts?.diagnosis && <section>
      <h3>{facts.diagnosis.uncertain ? "Cause unverified" : "Supported diagnosis"}</h3>
      <p>{facts.diagnosis.message}</p>
      {!!facts.diagnosis.citations.length && <p>Evidence · {facts.diagnosis.citations.join(", ")}</p>}
    </section>}
    {facts?.drafts && <details>
      <summary>Customer update and technical escalation · {facts.drafts.status}</summary>
      <h3>Customer update</h3><p>{facts.drafts.customer.update}</p><p>{facts.drafts.customer.retest}</p>
      <h3>Technical escalation</h3><p>{facts.drafts.technical.summary}</p>
      <ol>{facts.drafts.technical.reproduction.map(step=><li key={step}>{step}</li>)}</ol>
      <p>Expected · {facts.drafts.technical.expected}</p><p>Actual · {facts.drafts.technical.actual}</p>
      <ul>{facts.drafts.technical.timeline.map((event,index)=><li key={index}>{event.at} · {event.actor} · {event.action}</li>)}</ul>
      <p>References · {facts.drafts.technical.references.join(", ") || "Evidence unavailable"}</p>
      <p>{facts.drafts.technical.retest}</p>
      <button onClick={()=>downloadJson("customer-update",facts.drafts!.customer)}>Download customer draft</button>
      <button onClick={()=>downloadJson("technical-escalation",facts.drafts!.technical)}>Download technical draft</button>
    </details>}
    {facts?.proposal && <section>
      <h3>Human review of proposed action</h3>
      <p>{facts.proposal.prerequisite}</p><p>{facts.proposal.risk}</p>
      <label>Operator rationale <input maxLength={160} value={reason} onChange={event=>setReason(event.target.value)} /></label>
      <button disabled={busy || !reason.trim()} onClick={()=>void record("Accepted")}>Record acceptance</button>
      <button disabled={busy || !reason.trim()} onClick={()=>void record("Declined")}>Record decline</button>
      {decision && <p role="status">{decision}</p>}
    </section>}
    {facts?.unknowns.map(unknown=><p key={unknown}>{unknown}</p>)}
    {!!facts?.guidance?.length && <details>
      <summary>Current runbook guidance</summary>
      <ul>{facts.guidance.map(section=><li key={section.reference}><strong>{section.reference}</strong> · {section.excerpt}</li>)}</ul>
      <p>Lexical baseline · {facts.lexicalBaseline?.map(section=>section.reference).join(", ") || "No matching section"}</p>
    </details>}
    {error && <p role="alert">{error}</p>}
    {draft && <div role="status">
      {draft.clarification.length ? <ul>{draft.clarification.map(question=><li key={question}>{question}</li>)}</ul> : <>
        <p>{draft.unit} · {draft.reference} · {draft.urgency}</p>
        <p>{draft.symptom}</p>
      </>}
    </div>}
  </section>;
}
