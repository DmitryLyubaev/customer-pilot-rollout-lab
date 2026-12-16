# Scripted matched task study

Each pair uses the same task and expected outcome. The automation uses the normal navigation for the unassisted path and the contextual shortcut for the assisted path. It counts clicks and field entries between the Adoption screen and the verified outcome. Recovery uses two independently committed fixture receipts with the same starting conditions. The fixture records whether observations are correct and whether the script had to correct an action.

| v98 task | Unassisted steps | Assisted steps | Unassisted time | Assisted time | Outcome |
| --- | ---: | ---: | ---: | ---: | --- |
| Import: identify the held owner row | 3 | 3 | 353 ms | 431 ms | Both correct. Assisted path slower. |
| Review: identify superseded sign-off | 2 | 2 | 175 ms | 288 ms | Both correct. Assisted path slower. |
| Recovery: verify the exact original receipt | 6 | 5 | 766 ms | 587 ms | Both correct. Assisted path saved one step. |

The six paths completed without rework on this machine. There were zero human participants and no model calls. The timings describe one local automation run and vary with runtime conditions. [Raw matched outcomes](evidence/enterprise/v98/study.json)

Run `npx playwright test e2e/enterprise-study.spec.ts --retries=0` with `REVIEW_TEST=1` and local PostgreSQL and Worker dependencies. Set `ENTERPRISE_STUDY_DIR` to save a new result. The Node unit test also checks that a failed or slower assisted result stays visible.

## Fictional feedback and retest

The simulated intake lead asked the lab to open the mapping panel from its recurring owner warning. The v98 import pair both took three clicks, including an extra mapping-panel click after the assist link. A second piece of fictional feedback asked to shorten the route from a reviewed case to the release evidence.

| Item | Impact | Frequency | Confidence | Effort | Priority |
| --- | ---: | ---: | ---: | ---: | ---: |
| Open and focus the mapping panel | 3 | 2 | 0.75 | 1 | 4.5 |
| Shorten the release evidence route | 2 | 1 | 0.50 | 2 | 0.5 |

These synthetic ratings use impact times frequency times confidence divided by effort. The shipped mapping link opens the existing panel and moves keyboard focus to its summary. The same held-row check passed in two assisted clicks versus three on the unassisted path. Review still took two clicks in both runs and the assisted review stayed slower. The browser timings varied between runs. [Raw retest](evidence/enterprise/v99/study.json)
