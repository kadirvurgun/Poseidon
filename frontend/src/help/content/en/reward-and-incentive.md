---
key: reward-and-incentive
title: Reward and incentive
roles: [DPA / HSEQ, Shore Operations, Crew, Tenant Admin]
permissions: [reward.nomination.create, reward.program.manage, reward.program.publish, reward.review.assign, reward.evidence.verify, reward.review.decide, reward.award.reserve, reward.award.approve, reward.fulfillment.record, reward.appeal.assign, reward.appeal.decide]
related: [recognition-review, idea-inbox, safety-events]
screenshots: []
reviewed: false
---
## What this page is for
Runs the reward side of recognition programs: scoring rubrics and the reward catalog, independent review of nominations, the points ledger, controlled awards against a budget and stock, and appeals. Points are not money and this page never moves money.

## Who uses it
- **Program designer:** writes rubrics and catalog items and sets a program's reward mode (`reward.program.manage`).
- **Publisher:** approves a rubric or catalog revision that somebody else wrote (`reward.program.publish`).
- **Review coordinator:** opens a review and assigns an independent reviewer (`reward.review.assign`); verifies evidence (`reward.evidence.verify`).
- **Reviewer:** scores the criteria and decides (`reward.review.decide`).
- **Award staff:** reserves (`reward.award.reserve`), approves as budget owner (`reward.award.approve`) and records an internal handover with proof (`reward.fulfillment.record`).
- **Appeal coordinator and reviewer:** assigns and decides appeals (`reward.appeal.assign`, `reward.appeal.decide`).
- **Every employee with a nomination right:** sees their own decided nominations, own points and own awards, and can appeal.

## Before you start
- Programs and nominations are written on the **Recognition** page. Choose the reward mode here while the program is still a draft.
- A points or controlled-award program needs a published rubric; its free-text criteria must be empty.
- A controlled-award program needs a budget reference, amount and currency.

## Step by step
1. **Rubrics and catalog:** press **New rubric**, enter criteria whose weights add up to exactly 1, save the draft and **Submit**. Another person **Approves** it.
2. **Programs:** choose a draft program, set **Mode**, **Rubric** and, for controlled awards, the budget; press **Save**. Then submit and publish the program on the Recognition page.
3. **Nominations and reviews:** choose a nomination in review and press **Open review**. **Assign** an independent reviewer and **Verify evidence**.
4. The assigned reviewer enters a score and an evidence reference for every criterion, declares no conflict of interest, writes a reason and presses **Record decision**.
5. **Awards:** from an approved decision, **Request award** with a published catalog item; then **Reserve**, **Approve** by the budget owner and **Confirm handover** with a proof reference.
6. **Points ledger:** a reviewer can **Reverse** points with a reason, up to what is left of the credit.
7. **Appeals:** the recipient presses **File appeal** on the decided review; an appeal coordinator **Assigns** an independent reviewer, who **Records the outcome**.

## What the states mean
- **Draft / In review / Published / Retired:** the lifecycle of a rubric or catalog revision. A published revision never changes; a retired one is not offered for new use.
- **Blocked:** no independent reviewer is available; the review waits and is never approved automatically.
- **Possible duplicate:** another nomination names the same event; a person decides, nothing is deleted.
- **Unknown (grey):** a score is missing; it is never counted as zero.
- **Requested / Reserved / Approved / Delivered / Returned / Cancelled:** award states. A return keeps the committed budget because a financial refund is not handled here.
- **Upheld / Overturned / Reassess:** appeal outcomes. Overturned and reassess reverse what is left of the points; nothing negative is recorded about the person.

## What you cannot do / caution
- Nobody approves their own rubric, reviews their own nomination or one they wrote, or approves an award they reserved or receive. A second account of the same person counts as the same person.
- A total above the program limit is refused, never cut down.
- There is no public ranking and no AI suggestion. Rewards and points never drive hiring, dismissal, promotion, discipline or health decisions.
- Never write health data or the identity of a confidential reporter in any field.
- External dispatch, monetary awards, team nominations, ledger adjustments, announcements and report export are not available in this release.

## If something goes wrong
- **You are not independent for this step:** another authorised person must act.
- **The total is above the program limit:** check the scores; the server does not reduce them.
- **No stock is left / Not enough budget:** another reservation took it; nothing was changed.
- **Someone changed this record:** reload the page and try again.

## Related pages
