---
key: workflow-engine
title: Workflow and approvals
roles: [Tenant Admin, Support / Engineering]
permissions: [workflow.read, workflow.draft, workflow.approve, workflow.publish, workflow.start, workflow.operate, workflow.task.decide]
related: [connector-catalog, integration-mapping, tenant-configuration, user-admin]
screenshots: []
reviewed: false
---
## What this page is for
The page opens with two tabs:
- **Pending approvals:** the records waiting for a decision (record, module, vessel, awaited decision, waiting time). **View** opens the record in its module.
- **Workflow definitions:** the list of written definitions. **New**, **View**, **Edit** (only a draft or a returned definition) and **Delete / Deactivate** are here. A first draft that was never submitted can be deleted; its history is kept. Inactive definitions appear with **Show inactive definitions**.

Use this page to see who decides on which record today. You can also write a workflow, have it approved and published, and run it for a real record. A run gives tasks to people and keeps the deadlines.

**The module keeps its own rules.** The decision on the record is always given on the page of its module. A run reads that decision and never gives it.

## Who uses it
- **Reader** (`workflow.read`): sees the steps, the runs and the own tasks.
- **Writer** (`workflow.draft`): writes definitions, the working calendar and the list of approvers.
- **Approver** (`workflow.approve`): approves these texts.
- **Publisher** (`workflow.publish`): puts an approved version into use.
- **Starter** (`workflow.start`): starts a run for a waiting record.
- **Operator** (`workflow.operate`): assigns other people and cancels a run.
- **Decider** (`workflow.task.decide`): gives additional decisions.

No role has these permissions at first. A person who manages the accounts gives them.

## Before you start
- You see only the record types and vessels that you may read. This page gives no extra access.
- To see definitions and settings, your access must cover all vessels of the company.
- You need at least three accounts: a writer, an approver and a person who decides on the record.

## Step by step
**Enter the settings of the company**
1. Open **Working calendar and approvers**. Press **New**, choose the company and **Working calendar**, and save with **New setting**.
2. Press **Edit draft**. Enter the name, the time zone, the working hours and the holidays. Press **Save draft** and read the examples.
3. Press **Submit for review**. Another person presses **Approve the setting**.
4. Do the same for **Approvers** of the record type. Choose the people for every step of the module and enter the times.

**Write and publish the workflow**
1. Open **Approval steps today** and press **New**. The draft contains the steps that the module has today.
2. Press **Edit draft**. Enter the risk level and the owner. Add an **Additional decision** if you need one and name the people.
3. Press **Submit for review**. Another person presses **Approve the text**.
4. A person who did not write the text presses **Publish the approved version**.

**Run it**
1. Open **Runs**. Choose the record type and the record, then press **Start a run**.
2. Every person finds the task under **My tasks** and in the mobile task center.
3. For an additional decision, open the run, enter a reason and press the decision.
4. For a step of the module, press **Open the record** and decide there. The run reads the decision after about a minute. **Check the record now** does it at once.

## What the states mean
- **Text approved:** a second person agreed with the text. It is in use only after the publication.
- **Running:** a person has an open task.
- **Blocked:** the run cannot continue. The reason is written next to it. The record is not stopped.
- **Due soon, Overdue, Overdue and escalated:** calculated from the working calendar at every reading.
- **The module decided before all steps of the workflow were done:** the decision of the module is valid. An additional decision of the workflow is missing.
- **The source could not be read:** the number is unknown. It is not zero.

## What you cannot do / caution
- A run cannot approve a record. Nobody is approved by time or by absence.
- You cannot remove, skip, repeat or move a step of the module.
- A new version of a text or a setting does not change an open run. The run shows the versions it uses.
- A person who wrote or submitted a text cannot approve or publish it. An author of the record cannot take a step for it. An author who is an operator can neither cancel the run nor assign people.
- One person gives only one additional decision in a run.
- After a run ended, the same submission cannot be started again. A cancelled run can be started again only if nobody had voted. After a vote, decide on the page of the module or submit the record again.
- Reminders are shown on the pages. The product sends no e-mail for them.
- Confidential safety reports and their investigation never appear here and are never counted.

## If something goes wrong
- **No approved working calendar for the company:** enter the calendar and have it approved.
- **A person does not have the permission of the module:** choose another person or ask the person who manages the accounts.
- **Too few people can take this step:** an operator enters a reason and assigns another person. The list shows only people named in the approved texts. If it is empty, cancel the run and have a new list of approvers approved.
- **The record changed or was withdrawn after the start:** cancel the run. Submit the record again and start a new run.
- **This record changed elsewhere:** press **Reload**, then enter your change again.

## Related pages
