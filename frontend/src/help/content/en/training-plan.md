---
key: training-plan
title: Training plan
roles: [HR manager, Training coordinator, Master]
permissions: [training.read, training.plan, training.record, training.verify]
related: [competency-management, crew-qualification-review, position-definitions, crew-hr-dashboard]
screenshots: []
reviewed: false
---
## What this page is for
Keeps training plan items per person and vessel: requirement, due date, planned date, provider and state. With a vessel chosen, the gaps of the training matrix can be put on the plan.

## Who uses it
- **HR manager / training coordinator:** reads the plan and adds items (`training.read`, `training.plan`).
- **Recorder:** records the completion (`training.record`).
- **Second person:** verifies the completion record (`training.verify`).

## Before you start
- To see matrix gaps, open the address with a vessel (`?vessel=`); this needs the right to read crew and competence data.

## Step by step
1. Enter the person and title with **New plan item**, or add a matrix gap with **Put on the plan**.
2. Save the planned date and provider and press **Schedule**.
3. When the training is done, enter the completion date with **Record completion**.
4. Another person verifies the record with **Verify**.

## What the states mean
- **Planned / Scheduled:** open item; **Overdue** shows when the due date has passed.
- **Completed:** a completion was recorded; it is not a verification.
- **Verified:** a second person checked the record; it is not fitness for duty.
- **Fit for duty – not decided here:** a person decides fitness in the qualification review.
- **Cancelled:** closed with a reason.

## What you cannot do / caution
- The person who recorded a completion cannot verify the same record.
- A completion dated in the future cannot be recorded.
- Gaps you may not read, or that are not configured, are never shown as "no gap".

## If something goes wrong
- **There is already an open plan item for this person:** update the existing item.
- **Scheduling needs a planned date and a provider:** save them first.

## Related pages
