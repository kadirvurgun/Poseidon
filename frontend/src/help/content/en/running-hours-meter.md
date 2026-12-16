---
key: running-hours-meter
title: Running hours and meter readings
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read, maintenance.read]
related: [condition-monitoring, job-pool, asset-reliability]
screenshots: []
reviewed: false
---
## What this page is for
Shows the running-hours counters of the vessel, their latest readings and the reading history. An authorized user records a new reading on the same page.

## Who uses it
- **Chief Engineer / Technical Superintendent:** to record and follow counters.

## Before you start
- You need equipment and maintenance read permission (`equipment.read`, `maintenance.read`). Recording a reading needs measurement write permission (`maintenance.measurement.write`).
- The page opens on the records of every vessel in your scope; for one vessel use the **Vessel** field above the list.

## Step by step
1. Find the row of the counter or measurement point. A reading is never edited or deleted; a wrong one is followed by a new reading.
2. Press a counter code to open its reading history.
3. For a new record choose the equipment from the **Choose equipment** list.
4. Enter the counter, value and measuring time and press **Save reading**.
5. Press **Refresh** to update the list.

## What the states mean
- **Change:** the difference from the previous reading.
- **Freshness unconfigured:** there is no approved freshness period for this counter.

## What you cannot do / caution
- A running-hours counter cannot go back; the server refuses a lower value.
- Readings are user declarations; they do not count as verified.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
