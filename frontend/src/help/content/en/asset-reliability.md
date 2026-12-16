---
key: asset-reliability
title: Asset reliability
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read]
related: [technical-workspace, reliability-analytics, condition-monitoring, defects]
screenshots: []
reviewed: false
---
## What this page is for
Lists the identity, criticality, last verified maintenance, next due and open defects of every equipment. The **equipment and component card** opens from the equipment name and collects the data, maintenance plans, measurement points and components of one equipment.

## Who uses it
- **Chief Engineer / Technical Superintendent:** to follow maintenance and defects per equipment.

## Before you start
- You need equipment read permission (`equipment.read`). The maintenance, work order and defect columns depend on their own read permissions.
- The page opens on the records of every vessel in your scope; for one vessel use the **Vessel** field above the list.

## Step by step
1. Find the equipment in the list. A row, or **View**, opens its card.
2. Type an equipment code, name, maker or serial number in the **Search** box.
3. Press the equipment name; the equipment card opens.
4. Review plans, measurement points and components on the card.
5. To edit, use **Open source record** to go to the equipment hierarchy.
6. In the equipment hierarchy enter part number, failure consequence, redundancy, maintenance strategy, warranty, spare group, drawing and manual. Choose drawing, manual and the responsible role by name.

## What the states mean
- **Last maintenance:** the declared finish date of the newest independently verified work. Without a declared date it shows **Not recorded**.
- **Criticality unknown:** the equipment criticality is not declared.
- **Condition:** the worst current reading of the measurement points. It stays **Unknown** while a reading is missing, old or without an approved limit.
- **Return-to-service verification:** the newest return-to-service decision of a defect of this equipment. It is shown as recorded; nothing is decided here.
- **Not held in this product:** fields of the source analysis without a record or connected source. They are unknown, not empty or zero.

## What you cannot do / caution
- No reliability score is produced.
- With more than 2000 measurement points on a vessel the condition is not calculated here and stays **Unknown**.
- Redundancy, strategy and the other facts are statements of a person. Full redundancy removes no blocker and releases no equipment.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
