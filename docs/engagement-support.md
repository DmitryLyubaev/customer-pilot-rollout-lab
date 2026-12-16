# Review support runbook and pilot recommendation

| Situation | Operator action | Evidence to retain |
| --- | --- | --- |
| Import row held | Read the row and reason. Correct the synthetic source identifier or ambiguity, then dry-run again. | Input, accepted and held counts with source IDs. |
| Schedule changed after sign-off | Compare stable lines, confirm affected reviews and look for the superseded sign-off. An older tab needs a refresh and review of current evidence. | B1/B2/F1 revisions, changed lines and reviewed digests. |
| Dependencies are incomplete | Hold release and send the case for manual review. Have the responsible reviewer confirm the evidence links before obtaining fresh approvals. | Missing schedule or task dependency, owner and reason. |
| Reviewer unavailable | As partner, advance the demo clock to the deadline and reassign the unresolved task. Have the replacement reviewer inspect the current schedule and approve. | Reminder, escalation and reassignment in the timeline. |
| Release outcome unknown | Keep the original operation ID. Look up its receipt in a fresh session. If no receipt is verified, keep the case held and investigate the original operation. | Original trace, lookup trace, operation ID, revision and durable receipt count. |
| Second team needs a pause | Pause Banksia's new releases. Check an existing receipt and confirm Wattle's state. Run the team's current UAT before enabling again. | Team-scoped UAT, pilot decision and retained receipts. |

**Customer retest.** Ask the fictional partner to open WL-042 and compare the two B2 allocation lines. Have them confirm the unchanged F1 approval, the new sign-off and the original revision 2 receipt. Explain that the interruption affected the response after the lab recorded the release.

**Pilot recommendation.** Proceed with another synthetic rehearsal using partner sign-off and team-scoped UAT. Use the 24-hour inactivity threshold for the lab measures and keep open work separate from abandoned work. Treat the scripted outcomes as evidence of workflow behaviour. Real access management, participant usability testing, hosted operation and compliance are outside the verified pilot.
