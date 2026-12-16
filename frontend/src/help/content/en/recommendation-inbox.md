---
key: recommendation-inbox
title: Recommendation follow-up
roles: [Master, Chief Engineer, Technical Superintendent, DPA / HSEQ]
permissions: [recommendation.read, recommendation.write, service.report.read]
related: [service-engineer-report, safety-inbox, decision-center, poseidon-copilot]
screenshots: []
reviewed: false
---
## What this page is for
Use it to follow the written recommendations for each ship: who looks at each one, until when, and how it ended.

Recommendations come from two places: verified service reports and people who write one. There are no recommendations from AI.

## Who uses it
- **Master, Chief Engineer, Technical Superintendent, DPA / HSEQ:** read recommendations and set an owner and a date (`recommendation.write`).
- **Owner:** reviews, defers or closes the recommendation.

## Before you start
- The page opens on the recommendations of every vessel in your scope, with a **Vessel** column. Choose a vessel in the **Vessel** field of the list, or at the top, to see only its records in the same list. **New** first asks which vessel the recommendation is for.
- With a vessel selected, recommendations waiting in verified service reports are shown below the list.
- To see recommendations from service reports you need the permission to read service reports.

## Step by step
1. Press a row to read a recommendation, or press **New** and choose the vessel. **Back to list** returns to the list as you left it.
2. Press **Follow up** under **Recommendations in verified service reports without a follow-up**, or write a new one with **Record a recommendation**.
3. Choose the area and the priority and save.
4. On an open recommendation press **Edit**. Under **Owner, priority and date** set the owner and the due date and write a reason.
5. The owner presses **Start the review**.
6. The owner closes the recommendation with a result and a reason, or defers it to a new date.

## What the states mean
- **Open:** nobody has started the review.
- **In review:** the owner is working on it.
- **Deferred:** it will be looked at again on the recorded date.
- **Closed:** it was noted, is not followed, or is recorded elsewhere. Closed does not prove that work was done.
- **Cancelled:** the follow-up was dropped, with a reason.
- **Overdue:** the due date has passed and the recommendation is still open.

## What you cannot do / caution
- The text of a recommendation cannot be changed. It belongs to its source.
- The person who wrote or sent the recommendation or the service report cannot be the owner.
- This page creates no work order, defect or approval. Open the work on its own page if it is needed.

## If something goes wrong
- **The service report has changed:** cancel the follow-up. Follow the recommendation again when the new revision is verified.
- **Closed or cancelled by mistake:** write a reason and reopen it. It cannot be reopened when the service report has changed.
- **This record changed elsewhere:** press **Reload** and enter your change again.

## Related pages
