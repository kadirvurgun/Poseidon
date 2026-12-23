---
key: voyage-live
title: Voyage center
roles: [Master, Crew / OOW, Shore Operations]
permissions: [directory.read, operations.voyage.read, operations.voyage.write, operations.voyage.close]
related: [tenant-configuration, operations-workspace, noon-report, deck-daily-log, port-activity-sof]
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
- To close a voyage you need `operations.voyage.close`. The company must have an approved **Rule for closing a voyage** on the **Company rules** tab of **Parameters and system definitions**.

## Step by step
1. The page lists the records of every vessel you can see, with a **Vessel** column. To look at one vessel, choose it in the **Vessel** field above the list; no vessel is selected for you. Opening a row, or **View**, shows the record to read; **Edit** and **Cancel record** appear only where they are allowed.
2. Press **New**, choose the vessel if asked, write the voyage number, the ports and the planned times, and press **Save**. Times are in UTC. Under **Port calls** press **Add a port call**: order number, port from the approved **Port list**, terminal and planned times. Port activity records choose these calls.
3. When no field is missing, press **Set as planned**.
4. Use **Record the actual departure** when the ship has left and **Record the actual arrival** when it has arrived. To change a recorded time, write a reason.
5. If the plan changes, use **Open a new draft**. A voyage that has not started can be cancelled.
6. After the arrival, a person who never wrote this voyage opens **Close the voyage**, answers the questions of the company rule and writes a reason.
7. With one vessel chosen, read the values of the noon report and the deck log below the list; look at **Recorded at**.

## What the states mean
- **Planned:** the plan is complete. It is not a departure approval.
- **Departure recorded, no arrival:** a person wrote the departure time; there is no arrival time.
- **Closed:** a person closed the voyage. **Closings** shows the answers and the version of the rule.
- **Cancelled or closed, but a recorded time does not fit:** the record contradicts itself. Check it. A closed voyage whose time was corrected can be closed again.
- **Declared:** the value was written in a log or record; it is not verified.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.

## What you cannot do / caution
- The page shows no live position and calculates no arrival time. The product has no AIS or sensor connection.
- The vessel position section therefore says "not configured". The voyage status comes only from the times written by hand.
- A plan does not approve a departure, and an actual time does not prove an approval.
- A port call is never deleted. Withdraw it with a reason; its history stays. A planned call is no port approval and no arrival.
- Without an approved closing rule a voyage stays open. A required question that is unknown or answered with no also keeps it open.
- A closed voyage cannot be opened again.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
