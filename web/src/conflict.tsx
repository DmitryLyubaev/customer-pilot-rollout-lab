import { useState } from "react";
import { request, errorMessage } from "./shared";

type Fields = { booking: string; route: string; depot: string; visit: string };
type Review = { expected: Fields; evidence: string; matches: boolean; observed: { id: number; fields: Fields } };

export function ConflictReview({ reference, refresh }: { reference: string; refresh: () => Promise<void> }) {
  const [review, setReview] = useState<Review>();
  const [reason, setReason] = useState("");
  const [notice, setNotice] = useState("");
  async function act(action: "inspect" | "correct" | "resolve") {
    setNotice("");
    try {
      const response = await request<Review>("/api/rivergum/" + action,
        { reference, reason, evidence: review?.evidence }, { "X-Pilot-Role": action === "correct" ? "partner" : "operator" });
      if (action === "correct") {
        setReview(undefined);
        setNotice("The dispatcher corrected its route. Refresh the evidence.");
      } else if (action === "inspect") setReview(response);
      else await refresh();
    } catch (error) { setNotice(errorMessage(error)); }
  }
  return <section className="history">
    <h3>Support review · {reference}</h3>
    <div className="actions">
      <button onClick={() => act("inspect")}>Refresh evidence</button>
      {review && !review.matches && <button onClick={() => act("correct")}>Partner corrects route</button>}
    </div>
    {notice && <p role="status">{notice}</p>}
    {review && <>
      <table><thead><tr><th>Field</th><th>Expected</th><th>Job {review.observed.id}</th></tr></thead>
        <tbody>{(Object.keys(review.expected) as (keyof Fields)[]).map(key =>
          <tr key={key} className={review.expected[key] === review.observed.fields[key] ? "" : "failed-row"}>
            <th>{key}</th><td>{review.expected[key]}</td><td>{review.observed.fields[key]}</td>
          </tr>)}</tbody>
      </table>
      <div className="actions">
        <label>Resolution reason<input value={reason} onChange={event => setReason(event.target.value)}/></label>
        <button disabled={!review.matches || !reason.trim()} onClick={() => act("resolve")}>Link matching job</button>
      </div>
    </>}
  </section>;
}
