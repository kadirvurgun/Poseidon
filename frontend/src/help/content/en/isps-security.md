---
key: isps-security
title: ISPS certificates
roles: [Master, DPA / HSEQ]
permissions: [certificate.read, operations.record.read, operations.record.write, operations.record.verify, document.isps.read]
related: [certificate-command-center, solas-chapters, renewal-workflow]
screenshots: []
reviewed: false
---
## What this page is for
This page lists the certificates whose declared name, type or basis names the ISPS Code.

The panel **Ship records** on this page holds the security records of the ship. Each record is a company record kept for the ship.

## Who uses it
- **Master:** to see the dates and the file of these certificates.
- **DPA / HSEQ:** to follow them for all vessels.

## Before you start
- You need certificate read permission (`certificate.read`).
- The page shows only records that you may already read in the module that owns them.
- To read the ship records you need `operations.record.read`; to write them `operations.record.write`; to verify them `operations.record.verify`. Security records also need the security document right (`document.isps.read`).

## Step by step
1. Open the page. Choose a vessel, or leave the list on all vessels.
2. In **Certificates that name the ISPS Code**, look at the number, the issuer and the expiry date.
3. Find the rows without a file or a date.
4. Press the name of a record to open the screen that owns it, and do the work there.
5. In **Ship records**: choose the record kind, write a draft (each field is known with a value, unknown with its reason, or not answered), submit it, and let another person verify it. A correction is a new version; the old text stays readable in the history.

## What the states mean
- **Human verification:** what a person recorded about the declared fields. It is not an approval of the flag or the class.
- **No certificate file is linked:** the record has no document. Open the certificate center to add it.
- **No date is recorded:** the record has no date. The state is unknown.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.
- **Draft / Submitted / Returned / Verified / Not conclusive / Retraction requested / Retracted / Withdrawn:** the state of the ship record. A person who wrote, changed or submitted any version of a record cannot verify it.
- **Total unknown:** a quantity is missing or disputed, or the units differ. Unknown is never zero.

## What you cannot do / caution
- The list finds certificates only by the words of their declared name, type and basis. A certificate without these words is on the certificate register page.
- The content of the ship security plan is never shown here. Security records are shown only in their own panel, to people with the security document right.
- Certificate fields are declared values. A date in the future does not prove that the certificate is valid.
- Outside the panel **Ship records** the page only reads. Nothing on it gives an authority.
- An electronic record book is a company record. The page shows "flag acceptance not recorded" unless the company recorded and another person verified the acceptance as its own document; the page never claims a flag State approval.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
