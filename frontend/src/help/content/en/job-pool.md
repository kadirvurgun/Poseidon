---
key: job-pool
title: Maintenance job pool
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read, maintenance.read, maintenance.write, maintenance.history.read, maintenance.job.approve]
related: [maintenance-history, work-order-center, running-hours-meter]
screenshots: []
reviewed: false
---
## What this page is for
Shows the maintenance jobs of the vessel: what the job is, when it repeats, what it needs, and the maintenance plans that use it. A job starts as a draft. Another person publishes it.

## Who uses it
- **Chief Engineer / Technical Superintendent:** to define maintenance jobs and see where they are used.

## Before you start
- You need equipment and maintenance read permission (`equipment.read`, `maintenance.read`). Writing a job needs `maintenance.write`. Publishing and retiring need `maintenance.job.approve`. The history of a job needs `maintenance.history.read`.
- The page opens on the records of every vessel in your scope; narrow it with the **Vessel** column and filter.

## Step by step
1. Double-click a row, or select it and press **View**; that job opens. **Edit** opens its content.
2. Search the job by code or title.
3. Press a plan in the **Maintenance plans** column to open it.
4. For a new job press **New**, enter **Code** and **Title**, fill in what you know and press **Save draft**. A draft may be incomplete.
5. Choose equipment, positions, competences, spares and the checklist by name. Enter the duration in hours.
6. To change a job open it and press **Edit job content**. A change of a published job is a new draft. The published content stays in force and is shown as **In force** until another person publishes the draft.
7. A person who did not write the job opens it, reads it, gives a reason and presses **Publish** or **Retire**.
8. Press **History of the job** to read every saved revision, its decision, its reason and the role of the person.

## What the states mean
- **No plan:** the job is not used in a maintenance plan yet.
- **Draft / Published / Retired / Replaced:** the state of the job content. **Replaced** is an earlier publication. **Missing before publication** lists the answers that are still open.
- **Due / Not due / Review required:** the plan state calculated on the server.
- **Not held in this product:** fields of the source analysis without a record or connected source. They are unknown, not empty or zero.

## What you cannot do / caution
- You cannot publish a job you wrote or changed. Code and title of a saved job do not change, and no job is deleted.
- Publishing a job opens no work order, releases no work and grants no permit.

## If something goes wrong
- **The linked record is not available to you:** the message starts with the name of the field. Choose that link again; the rest of your draft is kept.
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
