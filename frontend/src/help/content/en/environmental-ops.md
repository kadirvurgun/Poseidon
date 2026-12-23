---
key: environmental-ops
title: Environmental operations
roles: [Master, Chief Engineer, DPA / HSEQ]
permissions: [directory.read, operations.record.read, operations.record.write, operations.record.verify, env.book.acceptance.verify]
related: [operations-workspace, engine-daily-log, fuel-bunker-log, safety-events]
screenshots: []
reviewed: false
---
## What this page is for
Environmental operations shows the bilge, sludge and environmental control values of the engine log, the ballast activity of the deck log, fuel records and open environmental events.

The panel **Ship records** on this page holds the oil, cargo (NLS), garbage and other environmental record books and the acceptance of an electronic book. Each record is a company record kept for the ship.

## Who uses it
- **Chief Engineer:** to go through the environmental values written in the logs.
- **Master and DPA / HSEQ:** to follow open environmental events.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- The page covers ships only; tugs are not listed.
- To read the ship records you need `operations.record.read`; to write them `operations.record.write`; to verify them `operations.record.verify`.
- The company's record of an accepted electronic book is verified only with `env.book.acceptance.verify`, which no role bundle carries, for a vessel you may change.

## Step by step
1. The page lists the records of every vessel you can see, with a **Vessel** column. To look at one vessel, choose it in the **Vessel** field above the list; no vessel is selected for you. The sections below appear under the list when a vessel is chosen.
2. In the engine log section, find records declared as **review required** or **attention**.
3. Follow open environmental events on the safety events screen.
4. Press the name of a record to open the screen that owns it, and do the work there.
5. Come back to the page and press **Refresh**.
6. To write a record, choose the record kind above the list, press **New**, write a draft (each field is known with a value, unknown with its reason, or not answered), submit it, and let another person verify it. A correction is a new version; the old text stays readable in the history.

## What the states mean
- **Declared:** the value was written in a log or record; it is not verified.
- **No record holds this information:** the logs were read, but these fields are not filled in.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.
- **Draft / Submitted / Returned / Verified / Not conclusive / Retraction requested / Retracted / Withdrawn:** the state of the ship record. A person who wrote, changed or submitted any version of a record cannot verify it.
- **Total unknown:** a quantity is missing or disputed, or the units differ. Unknown is never zero.

## What you cannot do / caution
- The page does not replace the oil, garbage or ballast water record book.
- It gives no discharge permission, special area check or limit calculation.
- Outside the panel **Ship records** the page only reads. Nothing on it gives an authority.
- An electronic record book is a company record. The page shows "flag acceptance not recorded" unless the company recorded and another person verified the acceptance as its own document; the page never claims a flag State approval.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
