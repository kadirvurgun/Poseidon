---
key: management-of-change
title: Management of change
roles: [DPA / HSEQ, Technical Superintendent, Master]
permissions: [hse.moc.read, hse.moc.write, hse.moc.review, hse.moc.approve, hse.moc.implement, hse.moc.verify, hse.risk.read]
related: [tenant-configuration, risk-assessment, safety-command, safety-inbox]
screenshots: []
reviewed: false
---
## What this page is for
Use it to take a change from the first draft to the end: equipment, procedure, regulation, software or crew organisation. You prepare the change, other people review and approve it, and every step on board is recorded afterwards.

**The company decides how the effect is assessed.** The method is a company rule on the **Company rules** tab of **Parameters and system definitions**. Without an approved method a change stays a draft.

## Who uses it
- **Preparer:** writes the change, assesses the effect and submits it (`hse.moc.write`).
- **Technical, safety and operations reviewers:** three different people (`hse.moc.review`).
- **Approver:** a further person, who also closes the change and decides about going back (`hse.moc.approve`).
- **Implementer:** records the work (`hse.moc.implement`).
- **Verifier:** checks the result; not a preparer, submitter or implementer (`hse.moc.verify`).

## Before you start
- The page opens on the changes of every vessel in your scope. **New** asks for the lead vessel of the change.
- A complete draft also needs an approved risk assessment of the vessel.
- Every affected vessel must be in your scope.

## Step by step
1. Press a row to read a change. The row commands offer **Edit** and cancelling, with a reason, only while the state allows them. For a new one press **New**, choose the lead vessel and enter a change number.
2. Fill in the fields. You can leave an unknown field empty and use **Save draft**.
3. Press **Record the impact assessment** and answer every question of the company method. An unknown answer is allowed, but the assessment then stays incomplete.
4. Complete the blocking items and press **Submit for review**. Three reviewers decide first, then another person gives the **Final approval**.
5. When the approved period has started, choose **Start the change** under **Recorded steps** and enter the work order or plan.
6. Use **Record work done** for each result: time, target states and evidence references.
7. Choose **Submit for verification** and answer every criterion.
8. The verifier records the result. After a positive result the approver chooses **Close the change**.
9. To go back, choose **Request going back** and assess the impact again. The approver decides, the work is recorded and the verifier checks the earlier state.

## What the states mean
- **Draft / Returned:** can be edited. An edit makes the earlier reviews and the impact assessment invalid.
- **The impact assessment is missing or not complete:** the effect is unknown. Nobody can submit or approve.
- **Approved, not applied:** the plan is approved. Nothing was changed.
- **Applied, not verified:** work was recorded; nobody has confirmed the result.
- **Review required:** the linked risk assessment changed, the temporary change expired or going back was requested.
- **Outside your scope:** you cannot act because you do not see every affected vessel.

## What you cannot do / caution
- "Defined by the company" is not an expert approval and not an acceptance by a class society or flag state.
- Everybody who prepared or submitted the change at any time can neither review, approve nor verify it.
- The approval is not a work permit. The product records steps; it changes nothing on board.
- A criterion that is not met or not known can never be verified as met. A change without recorded work cannot be verified either.
- If the linked risk assessment changes after submission, the change can no longer be approved or started.
- An expired temporary change is not extended or taken back by itself. It can no longer be verified or closed; choose **Request going back**. The same holds when the linked risk assessment changed.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
