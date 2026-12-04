---
key: emergency-readiness
title: Emergency readiness
roles: [Master, DPA / HSEQ, Chief Engineer]
permissions: [equipment.read, maintenance.read, defect.read]
related: [asset-reliability, defects, safety-command]
screenshots: []
reviewed: false
---
## What this page is for
Shows the last maintenance, next due and open defects of the equipment recorded as critical. It also names the parts of emergency readiness that have no record.

## Who uses it
- **Master, DPA / HSEQ and Chief Engineer:** to see the records of critical equipment together.

## Before you start
- The equipment read permission (`equipment.read`) is needed.
- Choose a vessel first. Without a vessel the page only shows the vessel list.

## Step by step
1. Choose the vessel.
2. Read the list of critical equipment.
3. Open the equipment card from the equipment name.
4. Open a defect to go to the defect record.

## What the states mean
- **Warning about undeclared criticality:** this equipment is not in the list but may be critical.
- **Not held in this product:** fields without a record or connected source. They are unknown, not empty or zero.

## What you cannot do / caution
- This page does not say whether the ship is prepared for an emergency.
- Scenarios, musters, drills and communication records are not held in this product. Use the emergency plan of the ship.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
