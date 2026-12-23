---
key: crew-assignments
title: Assignments and sign-on/off
roles: [Shore Operations]
permissions: [hr.assignment.read, hr.assignment.write, hr.assignment.approve, hr.actual.record]
related: [people-workspace, fleet, companies]
screenshots: []
reviewed: false
---
## What this page is for
This page plans who serves on which vessel or ashore, and records when people actually checked in and out. The plan and the actual times are kept apart: the plan never fills in an actual time.

## Who uses it
- **HR or crew planner:** prepares the plan.
- **An approver other than the planner:** approves the plan.
- **Supervisor:** records check-in and check-out.

## Before you start
- You need tenant-wide access and permission to read assignments. Planning, approving and recording are separate permissions.
- The person needs an active employment. See the People and organization page.
- For a vessel assignment the company role Operator must be recorded for the vessel and the whole period.

## Step by step
1. The page opens on every assignment in your scope (vessel and shore). Choose a **Vessel** to see one vessel; double-click a row or press **View** to open it.
2. Press **Plan assignment**. Choose the company and the employment, then **Vessel** or **Shore**.
3. For a vessel assignment choose the vessel and, if known, the position. Enter the plan time zone, the planned start and the planned end. Press **Save draft**.
4. Another authorized person opens the assignment, checks it, writes a reason and presses **Approve**.
5. When the person arrives or leaves, open **Record check-in or check-out**. Choose the type, the time zone and the time, and confirm.
6. To withdraw a plan use **Cancel record** and write a reason.

## What the states mean
- **Planned:** a draft plan. It does not reserve the person.
- **Approved:** the plan was approved by another person.
- **Not started / In progress / Completed:** derived only from the recorded check-in and check-out events.
- **Awaiting reconciliation:** an event does not fit the plan or the order, for example a check-out without a check-in. It stays recorded and does not change the actual times.
- **Not recorded:** there is no such information yet.

## What you cannot do / caution
- A check-in is only a time record. It does not show that the person is eligible, that safe manning is met or that the person is on board.
- You cannot approve a plan you prepared yourself.
- A recorded event is not changed or deleted.
- Contract, relief person, handover and travel are not recorded in POSEIDON yet.
- Do not write health or other personal details in the reason.

## If something goes wrong
- **The person already has an approved assignment in this period:** choose another period or cancel the other assignment first.
- **No operator is recorded for this vessel and period:** add the Operator role to the company on the People and organization page.
- **The period is outside the employment:** shorten the plan or check the employment dates.
- **Enter a valid date and time for this time zone:** the hour was skipped or repeated by a clock change. Use UTC for that hour.
- **The outcome is unknown:** press **Try again**. The same request is not recorded twice.

## Related pages
