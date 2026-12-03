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
- Choose a vessel first. Without a vessel the page only shows the vessel list.

## Step by step
1. Choose the vessel from the list.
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
