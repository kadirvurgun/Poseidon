---
key: mlc-certification
title: MLC certificates
roles: [Master, DPA / HSEQ]
permissions: [certificate.read, crew.welfare.read, crew.welfare.write, crew.welfare.verify]
related: [certificate-command-center, mlc-control, renewal-workflow]
screenshots: []
reviewed: false
---
## What this page is for
This page lists the certificates whose declared name, type or basis names the Maritime Labour Convention (MLC).

The panel **Ship records** on this page holds the DMLC records. Each record is a company record kept for the ship.

## Who uses it
- **Master:** to see the dates and the file of these certificates.
- **DPA / HSEQ:** to follow them for all vessels.

## Before you start
- You need certificate read permission (`certificate.read`).
- The page shows only records that you may already read in the module that owns them.
- To read the ship records you need `crew.welfare.read`; to write them `crew.welfare.write`; to verify them `crew.welfare.verify`.

## Step by step
1. Open the page. Choose a vessel, or leave the list on all vessels.
2. In **Certificates that name the MLC**, look at the number, the issuer and the expiry date.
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
- The product has no record for DMLC Parts I and II or labour inspections. Complaints and personal records of seafarers are never shown here.
- Certificate fields are declared values. A date in the future does not prove that the certificate is valid.
- Outside the panel **Ship records** the page only reads. Nothing on it gives an authority.
- An electronic record book is a company record. The page shows "flag acceptance not recorded" unless the company recorded and another person verified the acceptance as its own document; the page never claims a flag State approval.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
