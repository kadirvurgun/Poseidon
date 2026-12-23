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
| Assign another person while one is missing (only people named in the approved texts), cancel a run | Operator who did not write or send the record | `workflow.operate` |
| Give the decision on the record | The module's own page and command | The module's own permission |

Rules:

- A run writes only rows in the schema `workflow`. It reads the decision that the module recorded and has no command that could give it.
- The run pins the revision of the definition, the calendar and the approvers. A later version, a retired setting or the end of the publication changes no open run.
- An author of the record gets no task and gives no vote. One person gives at most one additional decision for each run.
- If the module decides before the steps of the run are done, or the record changes, the run becomes BLOCKED with its reason. The decision of the module stays. A run that was cancelled after a vote is not started again for the same submission.
- Due, reminder and escalation times are real working minutes of the approved calendar, including holidays and clock changes. Time never approves.
- A run is as visible as its record. A person without the reading right learns only that a task waits.
- A periodic check (`Workflow:AdvanceSeconds`, default 60, 0 switches it off) moves runs under the identity `system:workflow-runtime`. The button "Check now" does the same.

Not done: no e-mail or push message for a task. Tasks appear in My tasks, in the mobile task center and in the decision center. People can be chosen only from accounts of the configured memberships; invited accounts are not offered. Confidential safety reports have no workflow.

## Part 2: integration-hub, connector-catalog, integration-mapping, integration-events

An approved connector can be put into use for one vessel and one data area. Supported are controlled files (JSON, XLSX) and HTTPS JSON, incoming and outgoing.

| Step | Who | Permission |
|---|---|---|
| Write the connector and the mapping | Writer | `integration.connector.write`, `integration.mapping.write` |
| Approve both | Another person | `integration.connector.approve`, `integration.mapping.approve` |
| Put into use, pause, resume, end | Not an author of either | `integration.run.activate` |
| Start a run, read a file, end or repeat a run | Starter | `integration.run.start` |
| Accept or reject the content of a run | Nobody who started it or a run that it repeats. A scheduled run is not accepted by the authors of its definitions or by the person who put it into use | `integration.run.review` |
| Complete the import of accepted rows | The reviewer, in the same browser session | The permissions of the import and of the module |

All steps also need `integration.connector.read`, `integration.run.read` and access to all vessels of the company.

Rules:

- A use pins the revisions of the connector and the mapping. The server checks the configuration and the account of the person who put it into use before each request.
- Received rows are staged. Acceptance only opens an import; the records change through the preview and commit of the existing import.
- Outgoing content is vessel or equipment data without notes. Exactly the reviewed content is released or sent.
- Failed attempts are repeated after 1, 5 and 15 minutes, at most 4 attempts. Then a person repeats the run under the same idempotency number. An unknown result is never sent again automatically. For an export this includes every 408, 425, 429 and 5xx answer.
- Requests: https only, address from the server list, public address only, no redirect, proxy or cookie, 10 s to connect, 30 s in total, 1 MiB.
- Secrets stay in the server environment. A definition holds only the name and version of the entry.
- A check run stores no content and does not count for health.

UAT: `Integration:TestPartner:Enabled=true` adds a FICTIONAL partner and a FICTIONAL sample file (startup stops in Production). `Import:TrialCommitEnabled=true` is needed to complete the import. The demo fixtures add five FICTIONAL drafts for each company; none is approved or in use.

Not done: receiver for signed webhooks, SFTP, e-mail notices, both directions in one definition. A partner must send the POSEIDON record id as `record_key`.
