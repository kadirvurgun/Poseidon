---
key: management-of-change
title: Management of change
roles: [DPA / HSEQ, Technical Superintendent, Master]
permissions: [hse.moc.read, hse.moc.write, hse.moc.review, hse.moc.approve, hse.risk.read]
related: [risk-assessment, safety-command, safety-inbox]
screenshots: []
reviewed: false
---
## What this page is for
Use it to prepare a change **before** it is applied: equipment, procedure, regulation, software or crew organisation.

**Submission and approval are closed in this version.** The system must first calculate the effect on permits, operations, isolations, people and barriers. That calculation is not available yet. You can create, edit, list and cancel drafts.

## Who uses it
- **Preparer:** writes the change and submits it (`hse.moc.write`).
- **Technical, safety and operations reviewers:** three different people (`hse.moc.review`).
- **Approver:** a further person, not the preparer, the submitter or a reviewer (`hse.moc.approve`).

## Before you start
- Choose a vessel first. Without a vessel the page only shows the vessel list.
- A complete draft also needs an approved risk assessment of the vessel.
- Every affected vessel must be in your scope.

## Step by step
1. Press **New change** and enter a change number.
2. Fill in the fields. You can leave an unknown field empty and use **Save draft**.
3. Complete the items in the list of blocking items. **Impact calculation is not available yet** stays in the list; nobody can clear it.
4. Keep the draft. There is no submit button while the calculation is missing.
5. To drop a draft, enter a reason and press **Cancel change**.
6. When submission opens, three reviewers decide first and then another person gives the **Final approval**.

## What the states mean
- **Draft / Returned:** can be edited. An edit makes the earlier reviews invalid.
- **Impact calculation is not available yet:** the effect is unknown. Nobody can submit or approve, and no choice on this page changes that.
- **Approved, not applied:** the plan is approved. Nothing was changed.
- **The linked risk assessment changed:** a change in review can no longer be approved. A reviewer whose review is open returns it; after all three reviews cancel it and record a new change.
- **Review required:** the linked risk assessment changed or the temporary change expired.
- **Outside your scope:** you cannot act because you do not see every affected vessel.

## What you cannot do / caution
- Everybody who prepared or submitted the change at any time can neither review nor approve it, also not in a later round.
- The approval is not a work permit and does not apply the change.
- Applying, verifying, closing and rolling back are not open in this product.
- The effect on permits, isolations, people and barriers is not calculated.
- An expired temporary change is not extended or rolled back by itself.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
