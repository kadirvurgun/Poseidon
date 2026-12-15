---
key: maintenance-history
title: Maintenance history
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read, maintenance.read, workorder.read]
related: [work-order-center, job-pool, asset-reliability]
screenshots: []
reviewed: false
---
## What this page is for
Lists independently verified or closed work orders with the work done, findings, parts used and number of evidence items.

## Who uses it
- **Chief Engineer / Technical Superintendent:** to review past maintenance by equipment and period.

## Before you start
- You need equipment, maintenance and work order read permission (`equipment.read`, `maintenance.read`, `workorder.read`).
- The page opens on the records of every vessel in your scope; narrow it with the **Vessel** column and filter.

## Step by step
1. Double-click a row, or select it and press **View**; the record opens on its own vessel's page.
2. Narrow the period with **From** and **To**.
3. Use the **Search** box for a work order, equipment, job or finding.
4. Press the work order link for the work order record.

## What the states mean
- **Verified / Closed:** the recorded decision of a person who did not do the work.
- **Repeat defect: Unknown:** it cannot be calculated because the failure mode is not recorded.
- **Evidence:** number of files + number of readings.

## What you cannot do / caution
- Submitted but unverified work does not appear here.
- The verification time never replaces an undeclared finish date.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
