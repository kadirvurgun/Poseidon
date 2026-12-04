---
key: voyage-live
title: Voyage center
roles: [Master, Crew / OOW, Shore Operations]
permissions: [directory.read]
related: [operations-workspace, noon-report, deck-daily-log, port-activity-sof]
screenshots: []
reviewed: false
---
## What this page is for
In the voyage center the **voyage record** of the selected ship is kept by hand: ports, planned and actual times and the status. The page also brings the noon reports, deck logs, port events, departure decisions and downtime together. Position, speed, distance to go and ETA appear only **as they were written in the record**.

## Who uses it
- **Master and Chief Officer:** to go through the voyage records in order.
- **Shore Operations:** to see what the ship reported last.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- The page covers ships only; tugs are not listed.
- You need `operations.voyage.read` to see voyage records and `operations.voyage.write` to write them. To write, the vessel must be in your edit scope.

## Step by step
1. Open the page and choose a vessel in the list. No vessel is selected for you.
2. Open **New voyage**, write the voyage number, the ports and the planned times, and press **Save**. Times are in UTC.
3. When no field is missing, press **Set as planned**.
4. Use **Record the actual departure** when the ship has left and **Record the actual arrival** when it has arrived. To change a recorded time, write a reason.
5. If the plan changes, use **Open a new draft**. A voyage that has not started can be cancelled.
6. Read the values of the noon reports and deck logs below and check **Recorded at**.

## What the states mean
- **Planned:** the plan is complete. It is not a departure approval.
- **Departure recorded, no arrival:** a person wrote the departure time; there is no arrival time.
- **Cancelled, but an actual time is recorded:** the record contradicts itself; check it.
- **Declared:** the value was written in a log or record; it is not verified.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.

## What you cannot do / caution
- The page shows no live position and calculates no arrival time. The product has no AIS or sensor connection.
- The vessel position section therefore says "not configured". The voyage status comes only from the times written by hand.
- A plan does not approve a departure, and an actual time does not prove an approval.
- A voyage cannot be closed, because no closing rule has been approved.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
