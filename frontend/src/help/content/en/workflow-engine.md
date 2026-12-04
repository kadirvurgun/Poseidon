---
key: workflow-engine
title: Workflow and approvals
roles: [Tenant Admin, Support / Engineering]
permissions: [workflow.read, workflow.draft, workflow.approve]
related: [connector-catalog, integration-mapping, tenant-configuration, user-admin]
screenshots: []
reviewed: false
---
## What this page is for
Use this page to see who decides on which record today, and which records wait for a decision. You can also write a workflow definition and have the text approved by another person.

**No definition runs.** Every module keeps its own rules. An approved definition does not change, start or skip a decision.

## Who uses it
- **Reader** (`workflow.read`): sees the approval steps and the waiting records.
- **Writer** (`workflow.draft`): writes a definition.
- **Approver** (`workflow.approve`): reads the text and decides.

No role has these permissions at first. A person who manages the accounts gives them.

## Before you start
- You see only the record types that you may read. This page gives no extra access.
- To see definitions, your access must cover all vessels of the company.
- Agree on the risk level, the owner and the people for every additional decision before you write.

## Step by step
1. Open a record type in the list **Approval steps today**. Read who can decide, who cannot decide and what is needed first.
2. Open a waiting record from the list. Decide on the page of the module, not here.
3. Press **New workflow definition**. Choose the record type, enter a short code and a name, then press **Save draft**. The draft contains the steps that the module has today.
4. Press **Edit draft**. Enter the risk level and the owner.
5. Choose **Additional decision** in **Type of step** and press **Add step**. Enter the number of people and mark the named people.
6. Connect the step with **Add way out**. Change the way out of the step before it, so that it leads to the new step.
7. Press **Save draft** and correct the items in the list **Blocking items**.
8. Enter made-up values and people under **Try with sample input** and press **Check**.
9. Press **Submit for review**. Another person enters a reason and presses **Approve the text**, **Return** or **Reject**.

## What the states mean
- **Text approved:** a second person agreed with the text. Nothing was started.
- **Does not run:** this is always shown, also after approval.
- **Shown only on the page of the module:** the waiting records are not counted here.
- **The source could not be read:** the number is unknown. It is not zero.
- **Stopped** in a sample: a value is empty or cannot be read, or one person would decide twice.

## What you cannot do / caution
- You cannot start a definition, give work to a person or decide on a record here.
- You cannot remove, skip, repeat or move a step of the module. Such a text cannot be submitted.
- You cannot set reminders, escalation or deadlines. The product has no working day calendar. A delegation is made on the page of the users.
- A person who wrote any version cannot decide, also not for a later version.
- Confidential safety reports and their investigation never appear here and are never counted.
- The list does not contain every decision of the product, for example decisions on controlled documents, work orders and competence.

## If something goes wrong
- **A way to approval goes past a step of the module:** connect the ways again so that every way to the approved end uses this step.
- **At a high or critical risk level every person must approve:** choose **Every person** instead of a minimum number.
- **A chosen person has no current account:** the account ended. Choose another person.
- **This record changed elsewhere:** press **Reload**, then enter your change again.

## Related pages
