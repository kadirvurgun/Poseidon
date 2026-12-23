---
key: crew-rotation-planner
title: Crew rotation plan
roles: [Shore Operations]
permissions: [crew.read, crew.rotation.read, crew.rotation.write, crew.rotation.review, crew.rotation.apply]
related: [crew-assignments, crew-eligibility]
screenshots: []
reviewed: false
---
## What this page is for
Lets you plan ahead who joins, who relieves whom, or who transfers to another vessel. A plan is a proposal. Only an approved plan can create a draft assignment, and it never signs anybody on.

## Who uses it
- **Crew planner:** prepares and submits the plan.
- **Another authorized person, who prepared no version:** approves the plan, sends it back or rejects it.
- **A person who may apply plans:** creates the assignment from the approved plan.

## Before you start
- You need permission to read rotation plans and access to the vessel. Preparing, reviewing and applying (`crew.rotation.apply`) are separate permissions. Applying also needs the right to write crew assignments.
- An approval needs the **handover rule** of the company. The page names it if it is missing.
- The person must have a crew record on a vessel you can see.
- Rights are granted one by one. `crew.rotation.apply` is given separately, and the approver also needs `crew.eligibility.read` to see the suitability check.
- A plan covers at most 366 days; a longer period cannot be checked and is refused.

## Step by step
1. Choose the vessel the person will join.
2. Look at the assignment and contract ends under **Current crew**.
3. Open **Add rotation plan**. Choose the person and the reason for the plan.
4. Enter the position, the relief date and the proposed period. For a relief also choose the assignment of the colleague who leaves. Press **Save draft**.
5. When nothing is missing, press **Submit**.
6. Another authorized person opens **Decision and history** and reads the sources: the suitability for the position on this vessel, and the travel data. POSEIDON has no travel data, so it is always unknown.
7. That person answers the questions of the handover rule, accepts every unknown source by name if the rule allows it, writes a reason and approves. Otherwise the person sends the plan back or rejects it.
8. While the approval is valid, choose **Create the assignment**. One draft assignment is created in the crew module.

## What the states mean
- **Draft:** being prepared.
- **Submitted:** waiting for another authorized person.
- **Sent back:** can be corrected and submitted again.
- **Approved:** can be applied until the time that is shown.
- **Assignment created:** the plan is finished. Continue in the crew module.
- **Rejected / Cancelled:** the plan is closed; its history is kept.

## What you cannot do / caution
- A person who wrote or submitted any version cannot approve the plan, even after it was sent back.
- The person may have no other assignment in the same period. End the current assignment in the crew module first.
- If the rule, the crew records or the period change after the approval, it can no longer be applied. Open a new draft or cancel the plan.
- A plan does not change safe manning, other assignments or travel. Use Assignments and sign-on/off for them.
- You cannot review a plan that you prepared.
- Do not write health, passport or family information in the notes.

## If something goes wrong
- **Required fields are missing:** complete the list under the plan.
- **A selected person or position is not available:** the record is no longer visible on this vessel. Refresh and choose again.
- **This step is not possible in the current status:** the plan has moved on meanwhile. Press **Refresh**.
- **The period is longer than 366 days:** shorten it in a new draft.
- **A person or position is not available when applying:** the crew of another vessel you cannot see may overlap, or the record is gone. Ask a person who sees all vessels involved.

## Related pages
