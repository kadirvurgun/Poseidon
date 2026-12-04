---
key: command-center
title: Command center
roles: [Master, Shore Operations, Technical Superintendent]
permissions: [directory.read]
related: [production-home, fleet-dashboard, vessel-dashboard, today]
screenshots: []
reviewed: false
---
## What this page is for
The command center puts the **waiting work** of the vessels you may read into one queue. It answers: "Which work waits for a decision or approval right now, and where is the record?" You can also search and go to the other command screens from here.

## Who uses it
- **Shore Operations / Technical Superintendent:** to see the waiting work of several vessels together.
- **Master:** to follow the open work of the own vessel by due date.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- Only the vessels you are authorised for are read.

## Step by step
1. Open the page. The time of the calculation is at the top.
2. Choose a vessel in the **Vessel** list or stay on **All vessels**. Some technical lists are read only for one selected vessel.
3. Press the name of a record in the **Work queue** table. The screen that owns the record opens; you do the work there.
4. In the sections below, open **Show records** to see the detail of each list.
5. To find a screen or a vessel, type its name in the search box and press **Search**.
6. When the work is done, come back and press **Refresh**.

## What the states mean
- **There is no open record in this list:** the source was read and no open record was found. This does not prove that there is no work to do.
- **This module has no record yet:** the state is unknown, not zero.
- **The source could not be read:** the list cannot be shown now. The code next to it names the reason.
- **At least …:** some work sources could not be read or are partial. The real number may be higher.

## What you cannot do / caution
- The page changes no record and gives no authority. The lists are not a readiness, safety or fitness decision.
- The queue is ordered only by due date and record time. Severity does not change the order; you decide what comes first.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
