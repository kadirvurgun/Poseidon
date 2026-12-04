---
key: reliability-analytics
title: Reliability analytics
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read, defect.read, operations.downtime.read]
related: [asset-reliability, operational-downtime, defects]
screenshots: []
reviewed: false
---
## What this page is for
Calculates confirmed failures, downtime and repair time per equipment from the records for the period you choose. A value without sufficient data stays unknown.

## Who uses it
- **Technical Superintendent / Chief Engineer:** to review equipment that fails often, based on records.

## Before you start
- You need equipment, defect and downtime read permission (`equipment.read`, `defect.read`, `operations.downtime.read`).
- Defects must be assessed; downtime records must be linked to the defect and verified.
- Choose a vessel first. Without a vessel the page only shows the vessel list.

## Step by step
1. Choose the vessel from the list.
2. Enter the **From** and **To (not included)** dates.
3. Press **Calculate**.
4. Read the **Missing data** column of every row.
5. Press the equipment name to open the equipment card.

## What the states mean
- **Confirmed failure:** an assessed defect with a verified technical downtime.
- **Awaiting confirmation:** a defect without assessment or verified downtime; it does not count as zero.
- **Not estimable:** there is no failure to calculate with in the period.
- **Unknown:** data is missing. MTBF is not calculated because running-hours readings are not validated.
- **Rank:** given only when every row has complete data.

## What you cannot do / caution
- Do not conclude that equipment missing from the list had no failures; it only has no linked downtime record.
- The page produces no safety decision or equipment fitness.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
