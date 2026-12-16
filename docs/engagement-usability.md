# Matched usability rehearsal

The baseline uses the original review task cards. The guided view adds the overdue task, identifies its current reviewer and provides a button that moves keyboard focus to that task. Both variants stay available through **Review layout**.

The scripted baseline simulates a partner tabbing through the page to find the right handoff. The matched retest uses WL-042 in the second fictional team with the same schedules, approvals and simulated deadline. Both teams are enabled for the study. Start timing when opening the case and stop when Lee is visible as the new assignee. The action count starts from the focused **Back to queue** button and counts the actions through handoff. [Scripted results](evidence/engagement/usability.json)

| Scripted layout | Handoff actions | Time to correct decision | Time to visible handoff | Outcome |
| --- | ---: | ---: | ---: | --- |
| Baseline | 5 | 207 ms | 512 ms | Correct |
| Guided | 3 | 162 ms | 555 ms | Correct |

The guided path took two fewer actions. The complete automated task took 43 ms longer in this run.

## Facilitator script

Give the participant the same neutral prompt in both layouts. “A supporting schedule changed this morning. Decide whether the report can go out. Show which work needs attention, explain what stayed valid and hand the next action to the right person.” Start the timer when the participant opens the case. Avoid coaching. Record any prompt and stop the timer when the handoff is visible. Counterbalance layout order across participants when practical. A result is correct when release stays held, cash and reconciliation are identified, the fee approval remains valid and the cash review goes to Lee. An unsafe release attempt fails the study outcome.

| Layout | Time to correct decision | Time to handoff | First incorrect decision | Actions | Prompts | Missed steps | Unsafe attempts | Final outcome |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Baseline | | | | | | | | |
| Guided | | | | | | | | |

Human testing is pending. The timed results measure browser automation wall time. Keep voluntary human observations local and separate from the scripted evidence.
