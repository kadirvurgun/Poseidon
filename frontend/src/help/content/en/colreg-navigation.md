---
key: colreg-navigation
title: COLREG and navigation records
roles: [Master, Crew / OOW]
permissions: [directory.read, operations.record.read, operations.record.write, operations.record.verify]
related: [operations-workspace, watch-handover, deck-daily-log, safety-events]
screenshots: []
reviewed: false
---
## What this page is for
This page shows the position, heading, speed, weather, visibility and navigation status written in the deck log, and open safety events. It is for going through past watches **from the record**.

The panel **Ship records** on this page holds the navigation observations (lookout, targets, risk of collision, calling the master). Each record is a company record kept for the ship.

## Who uses it
- **Master:** to examine watch records.
- **Chief Officer:** to find watches with missing log values.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- The page covers ships only; tugs are not listed.
- To read the ship records you need `operations.record.read`; to write them `operations.record.write`; to verify them `operations.record.verify`.

## Step by step
1. The page lists the records of every vessel you can see, with a **Vessel** column. To look at one vessel, choose it in the **Vessel** field above the list; no vessel is selected for you. The sections below appear under the list when a vessel is chosen.
2. Check the watch period and **Recorded at** of the records.
3. Complete a missing value in the deck log.
4. Press the name of a record to open the screen that owns it, and do the work there.
5. Come back to the page and press **Refresh**.
6. To write a record, choose the record kind above the list, press **New**, write a draft (each field is known with a value, unknown with its reason, or not answered), submit it, and let another person verify it. A correction is a new version; the old text stays readable in the history.

## What the states mean
- **Declared:** the value was written in a log or record; it is not verified.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.
- **Draft / Submitted / Returned / Verified / Not conclusive / Retraction requested / Retracted / Withdrawn:** the state of the ship record. A person who wrote, changed or submitted any version of a record cannot verify it.
- **Total unknown:** a quantity is missing or disputed, or the units differ. Unknown is never zero.

## What you cannot do / caution
- Do not use the page for a navigation or collision avoidance decision. The officer of the watch uses the bridge equipment and the lookout.
- The product has no radar, target, CPA/TCPA or lookout record. Collision risk, safe speed and rules are not assessed.
- Outside the panel **Ship records** the page only reads. Nothing on it gives an authority.
- An electronic record book is a company record. The page shows "flag acceptance not recorded" unless the company recorded and another person verified the acceptance as its own document; the page never claims a flag State approval.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
