---
key: chief-engineer-dashboard
title: Chief engineer dashboard
roles: [Chief Engineer, Technical Superintendent]
permissions: [directory.read]
related: [pms-command-center, maintenance-history, defects, critical-spares]
screenshots: []
reviewed: false
---
## What this page is for
The chief engineer dashboard shows the technical work of the selected vessel: overdue critical maintenance, open work orders, defect alerts, critical spare gaps, service reports, postponement requests and engine log reviews.

## Who uses it
- **Chief Engineer:** to plan the maintenance and review work of the day.
- **Technical Superintendent:** to follow the technical workload of the vessel.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- The page opens for one vessel. No vessel is selected for you.

## Step by step
1. Open the page and choose a vessel in the list. Press **Select another vessel** to change it.
2. Look at the overdue critical maintenance and defect sections first.
3. Press the name of a record and work on the plan, defect or work order on its own screen.
4. Look at **Service reports that wait for verification** and **Maintenance postponements that wait for a decision**.
5. In **Engine logs without a review record**, open the log and record your review.
6. When the work is done, come back and press **Refresh**.

## What the states mean
- **There is no open record in this list:** the source was read and no open record was found. This does not prove that there is no work to do.
- **This module has no record yet:** the state is unknown, not zero.
- **The source could not be read:** the list cannot be shown now. The code next to it names the reason.
- **Source freshness label:** if the maintenance source is old or its freshness is unknown, the row says so. Check the counters and records.

## What you cannot do / caution
- The page changes no record and gives no authority. The lists are not a readiness, safety or fitness decision.
- The dashboard does not say that a piece of equipment works. A job is closed only on its own screen, with evidence.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
