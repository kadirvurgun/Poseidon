---
key: voyage-live
title: Voyage center
roles: [Master, Chief Officer, Shore Operations]
permissions: [directory.read]
related: [operations-workspace, noon-report, deck-daily-log, port-activity-sof]
screenshots: []
reviewed: false
---
## What this page is for
The voyage center brings the noon reports, deck logs, port events, departure decisions and downtime of the selected ship together. Position, speed, distance to go and ETA appear only **as they were written in the record**.

## Who uses it
- **Master and Chief Officer:** to go through the voyage records in order.
- **Shore Operations:** to see what the ship reported last.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- The page covers ships only; tugs are not listed.

## Step by step
1. Open the page and choose a vessel in the list. No vessel is selected for you.
2. In **Noon reports**, check **Recorded at** of the first record.
3. Compare the navigation values with the deck log records.
4. Press the name of a record to open the screen that owns it, and do the work there.
5. Come back to the page and press **Refresh**.

## What the states mean
- **Declared:** the value was written in a log or record; it is not verified.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.

## What you cannot do / caution
- The page shows no live position and calculates no arrival time. The product has no AIS or sensor connection.
- The voyage and vessel position sections therefore say "not configured".
- The page only reads. It changes no record and gives no authority.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
