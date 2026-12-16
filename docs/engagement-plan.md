# Engagement review implementation plan

Preserve the v60 demos from main at afaf463. Build an opt-in local review workspace on its own branch and disposable PostgreSQL schema. React uses one Hono contract. The ASP.NET Core API validates team, persona, current evidence and transactional decisions. The Worker uses a configured loopback API origin. The billing simulator remains independent.

| Product | Increment and acceptance |
| --- | --- |
| 61 | Probe the Worker against the real API, then dry-run and import a synthetic spreadsheet twice. Compare accepted and held rows with the source. The Windows probe returned v60 through Wrangler and rejected malformed JSON with HTTP 400. |
| 62 | Show the queue, retained filters, exact task links and actionable empty and unavailable states. |
| 63 | Enforce simulated preparer, reviewer and partner roles, including team scope and self-review rejection. |
| 64 | Keep append-only evidence revisions and explicit task dependencies. Match stable line IDs and preserve identical retries. |
| 65 | Bind review decisions and partner sign-off to current evidence. Persist actor, rationale and time through restart. |
| 66 | Reopen exactly the affected tasks. Retain the fee review, hold missing dependencies and reject stale concurrent actions. |
| 67 | Present the two changed amounts, unchanged total and decision effects as accessible text. |
| 68 | Compare evidence-grounded offline draft replies with a rules-only baseline and expose read-only MCP evidence. |
| 69 | Advance a synthetic clock, deduplicate reminders and escalation, and revoke an old reviewer's assignment. |
| 70 | Enable the second team after its own UAT. Pause new releases and retrieve original receipts across outages and restart. |
| 71 | Derive adoption and rework measures from unique task events and validate a known answer key. |
| 72 | Run matched simulated usability tasks, retain the baseline, record the result and provide an operator handover. |

At each checkpoint run the smallest relevant red and green checks, retain the full suite, and advance VERSION with the release index. Verify local Wrangler routing, Vitest contracts, PostgreSQL state and Chromium flows. Capture an Aspire link between an original release and its recovery. The local readme will distinguish scripted evidence from human observations.
