---
key: fleet-dashboard
title: Fleet overview
roles: [Shore Operations, Technical Superintendent]
permissions: [directory.read]
related: [vessel-dashboard, executive-dashboard, fleet, analytics-reports]
screenshots: []
reviewed: false
---
## What this page is for
The fleet overview shows each vessel in one row: module indicators, the latest departure decision and open tug jobs. It answers: "Which vessel has which open records?"

## Who uses it
- **Shore Operations:** to see the authorised vessels side by side.
- **Technical Superintendent:** to find the vessel that has the open technical records.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- Only the vessels you are authorised for are read.

## Step by step
1. Open the page. The time of the calculation is at the top.
2. Choose ship or tug in the **Vessel type** list; the table becomes shorter.
3. Press a vessel name in the table. The [Vessel overview](/app/vessel-dashboard) page of that vessel opens.
4. Press a number; the source list of the vessel opens.
5. In the sections below, look at the latest departure decision of each vessel and the open tug jobs.
6. When the work is done, come back and press **Refresh**.

## What the states mean
- **There is no open record in this list:** the source was read and no open record was found. This does not prove that there is no work to do.
- **This module has no record yet:** the state is unknown, not zero.
- **The source could not be read:** the list cannot be shown now. The code next to it names the reason.
- **Unknown:** the vessel has no record in that module or it could not be read. This is not zero.
- **Not in scope:** the indicator does not apply to this kind of vessel.

## What you cannot do / caution
- The page changes no record and gives no authority. The lists are not a readiness, safety or fitness decision.
- Vessels are ordered by code. This is not a ranking and no total score is calculated.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
