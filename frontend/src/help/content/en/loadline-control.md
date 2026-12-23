---
key: loadline-control
title: Load line records
roles: [Master, Regulatory / Assurance]
permissions: [certificate.read, operations.port.read, operations.record.read, operations.record.write, operations.record.verify]
related: [certificate-command-center, port-activity-sof, departure-signoff, pre-survey-checklist]
screenshots: []
reviewed: false
---
## What this page is for
This page shows the load line certificates of one vessel and the draughts written in its port records.

The panel **Ship records** on this page holds the load line, freeboard and closing appliance checks. Each record is a company record kept for the ship.

## Who uses it
- **Master:** to see the latest recorded draughts next to the certificate.
- **Regulatory / Assurance:** to find certificates without a file or a date.

## Before you start
- You need certificate read permission (`certificate.read`).
- The draughts need port record read permission (`operations.port.read`).
- The page shows only records that you may already read in the module that owns them.
- To read the ship records you need `operations.record.read`; to write them `operations.record.write`; to verify them `operations.record.verify`.

## Step by step
1. Open the page and choose a vessel.
2. In **Certificates that name the load line**, look at the dates and the file.
3. In **Draughts in port records**, look at the time of the record and the values.
4. Read the real draughts on board before you decide anything.
5. Press the name of a record to open the screen that owns it, and do the work there.
6. In **Ship records**: choose the record kind, write a draft (each field is known with a value, unknown with its reason, or not answered), submit it, and let another person verify it. A correction is a new version; the old text stays readable in the history.

## What the states mean
- **Declared:** a person wrote the value. It is not a current measurement.
- **Human verification:** what a person recorded about the declared fields. It is not an approval of the flag or the class.
- **No certificate file is linked:** the record has no document. Open the certificate center to add it.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.
- **Draft / Submitted / Returned / Verified / Not conclusive / Retraction requested / Retracted / Withdrawn:** the state of the ship record. A person who wrote, changed or submitted any version of a record cannot verify it.
- **Total unknown:** a quantity is missing or disputed, or the units differ. Unknown is never zero.
- **Not ready, Ready, Unknown (load line result):** shown for the verified version in force. A draught above the draught of the recorded mark gives Not ready. A summer mark is compared with the summer draught; any other mark (winter, tropical, fresh water) is compared with its own seasonal draught, and without that draught the result is Unknown. Ready needs every reading and a comparison method chosen from the company's approved list of load line comparison methods; the method must be in the valid list both when the record was verified and now, so a method that was withdrawn or changed later gives Unknown. While a correction of the record is open or its retraction is requested, current use is on hold: the result is Unknown and the verified version in force stays readable under its own heading. No mean draught, density correction or stability is computed.

## What you cannot do / caution
- The page does not compare the draught with a load line and releases no departure. That decision stays with the Master.
- The product has no record for load line marks, freeboard or closing appliances.
- Outside the panel **Ship records** the page only reads. Nothing on it gives an authority.
- An electronic record book is a company record. The page shows "flag acceptance not recorded" unless the company recorded and another person verified the acceptance as its own document; the page never claims a flag State approval.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
