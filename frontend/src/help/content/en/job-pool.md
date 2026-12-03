---
key: job-pool
title: Maintenance job pool
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read, maintenance.read]
related: [maintenance-history, work-order-center, running-hours-meter]
screenshots: []
reviewed: false
---
## What this page is for
Shows the declared maintenance jobs of the vessel and the maintenance plans that use each job. The trigger, interval and next due of the plan appear next to the job.

## Who uses it
- **Chief Engineer / Technical Superintendent:** to define maintenance jobs and see where they are used.

## Before you start
- You need equipment and maintenance read permission (`equipment.read`, `maintenance.read`). Adding a job also needs maintenance write permission.
- Choose a vessel first. Without a vessel the page only shows the vessel list.

## Step by step
1. Choose the vessel from the list.
2. Search the job by code or title.
3. Press a plan in the **Maintenance plans** column to open it.
4. For a new job enter **Code** and **Title** and press **Add job**.

## What the states mean
- **No plan:** the job is not used in a maintenance plan yet.
- **Due / Not due / Review required:** the plan state calculated on the server.
- **Not held in this product:** fields of the source analysis without a record or connected source. They are unknown, not empty or zero.

## What you cannot do / caution
- A saved job cannot be changed or deleted on this page.
- Adding a job does not open a work order or grant a permit.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
