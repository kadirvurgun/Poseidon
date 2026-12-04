# OPEN-AUTOMATION: workflows and connectors that run

Status: AUTHORED_UNVERIFIED. The PostgreSQL tests are written and DEFERRED to CI. Independent QA is open.

Source: 54.03 Rev4 (with D03-01..03), 63.02, user decision of 04.12.2026 (a missing rule becomes a setting that the company enters and another person approves).

## Part 1: workflow-engine

An approved definition can be published and runs on a real record of the 21 supported record types.

| Step | Who | Permission |
|---|---|---|
| Enter the working calendar and the approvers of a record type | Writer | `workflow.read`, `workflow.draft` |
| Approve both and the definition | Another person, not an author or sender | `workflow.read`, `workflow.approve` |
| Publish the approved version | Not an author of the definition | `workflow.publish` |
| Start a run for a record that waits for its decision | Starter | `workflow.start` and the reading right of the module |
| Give an additional decision, hand a task over | Assigned person | `workflow.task.decide` |
| Assign another person, cancel a run | Operator | `workflow.operate` |
| Give the decision on the record | The module's own page and command | The module's own permission |

Rules:

- A run writes only rows in the schema `workflow`. It reads the decision that the module recorded and has no command that could give it.
- The run pins the revision of the definition, the calendar and the approvers. A later version, a retired setting or the end of the publication changes no open run.
- An author of the record gets no task and gives no vote. One person gives at most one additional decision for each run.
- If the module decides before the steps of the run are done, or the record changes, the run becomes BLOCKED with its reason. The decision of the module stays.
- Due, reminder and escalation times are real working minutes of the approved calendar, including holidays and clock changes. Time never approves.
- A run is as visible as its record. A person without the reading right learns only that a task waits.
- A periodic check (`Workflow:AdvanceSeconds`, default 60, 0 switches it off) moves runs under the identity `system:workflow-runtime`. The button "Check now" does the same.

Not done: no e-mail or push message for a task. Tasks appear in My tasks, in the mobile task center and in the decision center. People can be chosen only from accounts of the configured memberships; invited accounts are not offered. Confidential safety reports have no workflow.
