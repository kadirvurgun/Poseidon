---
key: loadline-control
title: Load line records
roles: [Master, Regulatory / Assurance]
permissions: [certificate.read, operations.port.read]
related: [certificate-command-center, port-activity-sof, departure-signoff, pre-survey-checklist]
screenshots: []
reviewed: false
---
## What this page is for
This page shows the load line certificates of one vessel and the draughts written in its port records.

## Who uses it
- **Master:** to see the latest recorded draughts next to the certificate.
- **Regulatory / Assurance:** to find certificates without a file or a date.

## Before you start
- You need certificate read permission (`certificate.read`).
- The draughts need port record read permission (`operations.port.read`).
- The page shows only records that you may already read in the module that owns them.

## Step by step
1. Open the page and choose a vessel.
2. In **Certificates that name the load line**, look at the dates and the file.
3. In **Draughts in port records**, look at the time of the record and the values.
4. Read the real draughts on board before you decide anything.
5. Press the name of a record to open the screen that owns it, and do the work there.

## What the states mean
- **Declared:** a person wrote the value. It is not a current measurement.
- **Human verification:** what a person recorded about the declared fields. It is not an approval of the flag or the class.
- **No certificate file is linked:** the record has no document. Open the certificate center to add it.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.

## What you cannot do / caution
- The page does not compare the draught with a load line and releases no departure. That decision stays with the Master.
- The product has no record for load line marks, freeboard or closing appliances.
- The page only reads. It changes no record and gives no authority.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
