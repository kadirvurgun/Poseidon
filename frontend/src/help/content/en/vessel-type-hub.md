---
key: vessel-type-hub
title: Vessel types
roles: [Shore Operations, Vessel Management, Technical Superintendent]
permissions: [directory.read]
related: [tanker-workspace, bulk-workspace, container-workspace, special-ship-profile]
screenshots: []
reviewed: false
---
## What this page is for
Vessel types shows the **recorded ship type** of each vessel and the type workspaces that list it. Vessels without a recorded type are in their own list.

## Who uses it
- **Shore Operations / Vessel Management:** to see the types in the fleet.
- **Technical Superintendent:** to find vessels without a type.

## Before you start
- You need directory read permission (`directory.read`).

## Step by step
1. Open the page. To look at one vessel, choose it in the **Vessel** field.
2. Read the names below a vessel; these are the workspaces that list it.
3. For a vessel without a type, press its name, open its profile and record the type there.
4. Press the name of a record to open the screen that owns it, and do the work there.
5. Come back to the page and press **Refresh**.

## What the states mean
- **Not recorded / Unknown:** the ship type was not entered or was declared as not known.
- **No type workspace recognizes this text:** the type is recorded, but its words match no workspace.

## What you cannot do / caution
- The ship type is free text and is not verified. The product never guesses a type.
- Being listed does not mean that a rule applies to the vessel.
- The page only reads. It changes no record and gives no authority.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
