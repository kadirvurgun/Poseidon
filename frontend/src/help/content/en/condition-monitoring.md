---
key: condition-monitoring
title: Condition monitoring
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read, maintenance.read]
related: [running-hours-meter, asset-reliability, defects]
screenshots: []
reviewed: false
---
## What this page is for
Shows the pressure, temperature, vibration and speed measurement points with latest reading, band and freshness.

## Who uses it
- **Chief Engineer / Technical Superintendent:** to follow equipment measurements against approved thresholds.

## Before you start
- You need equipment and maintenance read permission (`equipment.read`, `maintenance.read`).
- Bands are calculated only from the threshold policy defined for the tenant.
- The page opens on the records of every vessel in your scope; for one vessel use the **Vessel** field above the list.

## Step by step
1. Find the row of the counter or measurement point. A reading is never edited or deleted; a wrong one is followed by a new reading.
2. Read the band and freshness of the measurement point.
3. Press the code to open the reading history.
4. For a new reading choose the equipment and record the reading.

## What the states mean
- **Unconfigured:** there is no approved threshold; the reading does not count as normal.
- **Stale:** the latest reading is older than the freshness period.
- **Not enough validated readings:** a trend needs five validated readings; readings are user declarations, so no trend is calculated.

## What you cannot do / caution
- Threshold values are not shown or changed on this page.
- An alarm band does not open a defect or work order automatically.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
