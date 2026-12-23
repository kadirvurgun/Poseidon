---
key: production-home
title: Operational command home
roles: [Master, Shore Operations]
permissions: [directory.read]
related: [command-center, vessel-dashboard, departure-signoff, today]
screenshots: []
reviewed: false
---
## What this page is for
This page is the daily operations entry of the selected vessel. It shows recorded decisions (departure, tug readiness) and work that waits for a decision, and puts the open work into one queue by due date.

## Who uses it
- **Master:** to see where to start the work of the day.
- **Shore Operations:** to follow the waiting work of one vessel.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- The page opens for one vessel. No vessel is selected for you.

## Step by step
1. Open the page and choose a vessel in the list. Press **Select another vessel** to change it.
2. Look at the number of **Work that waits for a human decision or approval** first.
3. Press the name of a record in the **Work queue** table to open the screen that owns it.
4. In the sections, open **Show records** to look at recorded decisions and the other lists.
5. When the work is done, come back and press **Refresh**.

## What the states mean
- **There is no open record in this list:** the source was read and no open record was found. This does not prove that there is no work to do.
- **This module has no record yet:** the state is unknown, not zero.
- **The source could not be read:** the list cannot be shown now. The code next to it names the reason.
- **The validity window of the decision has passed:** the decision was made for its own time window. It cannot be reused for a new departure.

## What you cannot do / caution
- The page changes no record and gives no authority. The lists are not a readiness, safety or fitness decision.
- A recorded departure decision does not mean that the vessel can leave now. The decision belongs to the Master on the [Departure readiness and Master sign-off](/app/departure-signoff) screen.
- There is no connected source for voyage information; that section is not empty, it is not configured.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
