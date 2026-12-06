---
key: bwm-compliance
title: Ballast water records
roles: [Master, Chief Engineer, Regulatory / Assurance]
permissions: [certificate.read, daily.deck.read, operations.record.read, operations.record.write, operations.record.verify, env.book.acceptance.verify]
related: [certificate-command-center, deck-daily-log, environmental-ops, environmental-records]
screenshots: []
reviewed: false
---
## What this page is for
This page shows the ballast water certificates of one vessel and the ballast activity written in its deck logs.

The panel **Ship records** on this page holds the ballast water record book, the ballast water plan and treatment system, and the acceptance of an electronic book. Each record is a company record kept for the ship.

## Who uses it
- **Master and Chief Engineer:** to see recent ballast entries together with the certificate.
- **Regulatory / Assurance:** to find certificates without a file or a date.

## Before you start
- You need certificate read permission (`certificate.read`).
- The ballast entries need deck log read permission (`daily.deck.read`).
- The page shows only records that you may already read in the module that owns them.
- To read the ship records you need `operations.record.read`; to write them `operations.record.write`; to verify them `operations.record.verify`.
- The company's record of an accepted electronic book is verified only with `env.book.acceptance.verify`, which no role bundle carries, for a vessel you may change.

## Step by step
1. Open the page and choose a vessel.
2. In **Certificates that name ballast water**, look at the dates and the file.
3. In **Ballast activity in deck logs**, read the latest entries.
4. Press the name of a record to open the screen that owns it, and do the work there.
5. In **Ship records**: choose the record kind, write a draft (each field is known with a value, unknown with its reason, or not answered), submit it, and let another person verify it. A correction is a new version; the old text stays readable in the history.

## What the states mean
- **Human verification:** what a person recorded about the declared fields. It is not an approval of the flag or the class.
- **No certificate file is linked:** the record has no document. Open the certificate center to add it.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.
- **Draft / Submitted / Returned / Verified / Not conclusive / Retraction requested / Retracted / Withdrawn:** the state of the ship record. A person who wrote, changed or submitted any version of a record cannot verify it.
- **Total unknown:** a quantity is missing or disputed, or the units differ. Unknown is never zero.

## What you cannot do / caution
- The page does not replace the ballast water record book. The product has no record for treatment system tests or samples.
- The list finds certificates only by the words of their declared name, type and basis. A certificate without these words is on the certificate register page.
- A missing or unknown value does not mean compliant. The page gives no compliance verdict.
- Outside the panel **Ship records** the page only reads. Nothing on it gives an authority.
- An electronic record book is a company record. The page shows "flag acceptance not recorded" unless the company recorded and another person verified the acceptance as its own document; the page never claims a flag State approval.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
