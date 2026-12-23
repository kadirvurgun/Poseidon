---
key: technical-workspace
title: Technical readiness
roles: [Chief Engineer, Technical Superintendent]
permissions: [equipment.read]
related: [asset-reliability, pms-command-center, work-order-center, defects]
screenshots: []
reviewed: false
---
## What this page is for
Technical readiness shows the maintenance exceptions and the equipment list of the selected vessel on one page. The upper part is the same set of exception sections as the PMS command center; the lower part shows the last maintenance, next due and open defects of every equipment. The page does not produce a combined readiness result.

## Who uses it
- **Chief Engineer / Technical Superintendent:** to see the technical condition of the vessel with its source records.

## Before you start
- You need equipment read permission (`equipment.read`). Each section also depends on the read permission of its own module.
- Choose a vessel first. Without a vessel the page only shows the vessel list.

## Step by step
1. Choose the vessel from the list.
2. Read the exception sections; open **Why** on an item.
3. Find the equipment in the equipment list with the **Search** box.
4. Press the equipment name to open the equipment card.
5. Press a defect number to go to the defect record.

## What the states mean
- **Access required: not shown:** you may not read this source; no count is shown.
- **Review required:** the maintenance due could not be calculated; the reason code is shown next to it.
- **Equipment state — Draft / Active / Inactive:** the equipment hierarchy page (Technical › Equipment) shows the lifecycle of every item. **Draft** is not yet in use and is never shown as green or active; once its code and name are recorded, **Activate** makes it active. **Deactivate** and **Reactivate** ask for a reason of 3–500 characters. Inactive equipment is not deleted; it stays listed with its history, plans and records. Every change creates a new revision and an action history entry. Use the **Equipment state** filter to list equipment by state.
- **Not held in this product:** fields of the source analysis without a record or connected source. They are unknown, not empty or zero.

## What you cannot do / caution
- The page is read-only; it changes no record.
- The page makes no fitness or safety decision.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
