---
key: environmental-records
title: MARPOL and environmental records
roles: [Master, Chief Engineer, DPA / HSEQ]
permissions: [certificate.read, daily.engine.read, operations.fuel.read, hse.safety_event.read, operations.record.read, operations.record.write, operations.record.verify, env.book.acceptance.verify]
related: [environmental-ops, marpol-control, fuel-bunker-log, engine-daily-log, safety-events]
screenshots: []
reviewed: false
---
## What this page is for
This page collects the environmental records of one vessel: certificates that name MARPOL, values in engine logs, fuel records and all environmental events.

The panel **Ship records** on this page holds the oil, cargo (NLS), garbage and other environmental record books and the acceptance of an electronic book. Each record is a company record kept for the ship.

## Who uses it
- **Master and Chief Engineer:** to find an earlier environmental record.
- **DPA / HSEQ:** to read open and closed environmental events together.

## Before you start
- Each list needs the read permission of its module, for example `certificate.read`, `daily.engine.read` or `hse.safety_event.read`.
- The page shows only records that you may already read in the module that owns them.
- To read the ship records you need `operations.record.read`; to write them `operations.record.write`; to verify them `operations.record.verify`.
- The company's record of an accepted electronic book is verified only with `env.book.acceptance.verify`, which no role bundle carries, for a vessel you may change.

## Step by step
1. Open the page and choose a vessel.
2. Look at the certificates that name MARPOL.
3. Read the environmental values in the engine logs and the fuel records.
4. In **Environmental events, open and closed**, find the event you need.
5. Press the name of a record to open the screen that owns it, and do the work there.
6. In **Ship records**: choose the record kind, write a draft (each field is known with a value, unknown with its reason, or not answered), submit it, and let another person verify it. A correction is a new version; the old text stays readable in the history.

## What the states mean
- **Declared:** a person wrote the value in a log. The system did not measure it.
- **No certificate file is linked:** the record has no document. Open the certificate center to add it.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.
- **Draft / Submitted / Returned / Verified / Not conclusive / Retraction requested / Retracted / Withdrawn:** the state of the ship record. A person who wrote, changed or submitted any version of a record cannot verify it.
- **Total unknown:** a quantity is missing or disputed, or the units differ. Unknown is never zero.

## What you cannot do / caution
- The page does not replace the oil record book, the garbage record book or another statutory record book.
- The list finds certificates only by the words of their declared name, type and basis. A certificate without these words is on the certificate register page.
- A missing or unknown value does not mean compliant. The page gives no compliance verdict.
- Outside the panel **Ship records** the page only reads. Nothing on it gives an authority.
- An electronic record book is a company record. The page shows "flag acceptance not recorded" unless the company recorded and another person verified the acceptance as its own document; the page never claims a flag State approval.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
