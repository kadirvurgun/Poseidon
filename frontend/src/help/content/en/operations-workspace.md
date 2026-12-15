---
key: operations-workspace
title: Operations workspace
roles: [Master, Shore Operations]
permissions: [directory.read]
related: [ship-operations, voyage-live, departure-signoff, noon-report]
screenshots: []
reviewed: false
---
## What this page is for
The operations workspace is the entry page of the ship operations module. It shows departure decisions, logs without a review, port records that are not final and open downtime. From here you go to the voyage, arrival, environmental, COLREG and watch handover pages.

## Who uses it
- **Master:** to see the operational work that waits on the own ship.
- **Shore Operations / Vessel Management:** to see the work that waits on several ships.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- The page covers ships only; tugs are not listed.

## Step by step
1. The page lists the voyage records of every vessel you can see. To look at one vessel, use the **Vessel** field above the list.
2. Start with the first record of the work queue.
3. For details, go to the working page in **Related screens**.
4. Press the name of a record to open the screen that owns it, and do the work there.
5. Come back to the page and press **Refresh**.

## What the states mean
- **No review record:** no review was recorded for the latest version of the log.
- **Not submitted:** the downtime record is a draft that was not sent for review.
- **Declared:** the value was written in a log or record; it is not verified.

## What you cannot do / caution
- Without a selected vessel, the noon report and departure decision lists show only the latest record of each ship.
- There is no record for an operation plan or permit; the page does not allow an operation.
- The page only reads. It changes no record and gives no authority.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
