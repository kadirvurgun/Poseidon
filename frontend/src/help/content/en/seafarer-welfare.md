---
key: seafarer-welfare
title: Seafarer welfare and MLC records
roles: [Master, DPA / HSEQ]
permissions: [certificate.read, crew.read, crew.work_rest.read, crew.welfare.read, crew.welfare.write, crew.welfare.verify]
related: [mlc-certification, mlc-control, watchkeeping, confidential-reporting]
screenshots: []
reviewed: false
---
## What this page is for
It shows which records the product holds for one **ship** under the Maritime Labour Convention (MLC), and which it does not hold.

The panel **Ship records** on this page holds the welfare, employment agreement, wage, repatriation and medical access records and the DMLC records. Each record is a company record kept for the ship.

## Who uses it
- **Master and DPA / HSEQ:** to see before an inspection which record is kept outside the product, and to open the records that exist.

## Before you start
- You must choose a ship. The page does not open for tugs.
- The lists of certificates, crew and work and rest each need their own read permission; a list you may not read is left out of the page.
- To read the ship records you need `crew.welfare.read`; to write them `crew.welfare.write`; to verify them `crew.welfare.verify`.

## Step by step
1. Choose the ship; the IMO number, flag and gross tonnage come from the identity record.
2. Check the state and the due date of the MLC certificates.
3. Under **Declared crew positions and contract dates**, look for contracts that end or have no date.
4. Under **Work and rest records**, open the records that are not verified.
5. For the headings that are not configured, use the records of your own organization.
6. In **Ship records**: choose the record kind, write a draft (each field is known with a value, unknown with its reason, or not answered), submit it, and let another person verify it. A correction is a new version; the old text stays readable in the history.

## What the states mean
- **Declared:** the date was entered in the crew register; nobody saw a signed employment agreement.
- **Draft / Submitted / Verified:** the state of the work and rest record itself; it does not show that the limits were met.
- **The source of this information is not configured:** the product has no record for employment agreements, wages and repatriation, on-board complaints, accommodation and food inspections, medical care and the DMLC. The state is unknown.
- **Draft / Submitted / Returned / Verified / Not conclusive / Retraction requested / Retracted / Withdrawn:** the state of the ship record. A person who wrote, changed or submitted any version of a record cannot verify it.
- **Total unknown:** a quantity is missing or disputed, or the units differ. Unknown is never zero.

## What you cannot do / caution
- The page shows no names, health information or complaints, and does not create records for them.
- It does not decide MLC compliance. An empty list does not mean that nothing is missing.
- For a complaint or concern use **Confidential reporting** or the complaint procedure on board.
- An electronic record book is a company record. The page shows "flag acceptance not recorded" unless the company recorded and another person verified the acceptance as its own document; the page never claims a flag State approval.

## If something goes wrong
- **A list is missing:** check your read permission for that list; contact your tenant administrator if needed (13.03 §10).
- **The data could not be read:** check your connection and press **Try again**.

## Related pages
