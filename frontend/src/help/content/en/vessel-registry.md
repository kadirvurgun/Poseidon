---
key: vessel-registry
title: Vessels and tugs
roles: [Tenant Admin, Shore Operations]
permissions: [directory.read, directory.write]
related: [fleet, companies, tenant-configuration]
screenshots: []
reviewed: false
---
## What this page is for
The master data page where you define your company's vessels and tugs. When you start using the product you add your fleet here; a vessel added by mistake and never used can be deleted, and a vessel that leaves service is retired.

## Who uses it
- **Tenant administrator / fleet manager:** adds vessels and tugs, edits the definition, retires them.
- **Vessel editor:** records the registry particulars (IMO number, MMSI, call sign, tonnage) of the vessels they may edit.
- **Other users:** view the list and the vessel particulars.

## Before you start
- The company the vessel belongs to must exist on the **Companies** page.
- Creating a record needs tenant-wide directory management; without it the **New** button is not shown.

## Step by step
1. The list shows the whole fleet with its IMO number, MMSI and call sign. Search looks in code, name, IMO number, MMSI and call sign; **Column filters** select kind and status; click a column header to sort (values not yet recorded sort last).
2. Use **New**, enter code, name, kind (ship/tug) and company, and save.
3. On the record, **Edit registry particulars** opens the form for IMO number, MMSI, call sign, port of registry, build year, GT, NT, DWT and, for a tug, bollard pull. Every field is optional; leave unknown values empty. **Edit vessel particulars** opens the regulatory profile, where the values used for applicability (IMO, flag, type, class, tonnage) are entered with their source.
4. Open a row, or choose **View** in its row menu, to open the record; **Edit** changes the code and name. In **Identity history** on the record page, add name, flag, registered owner, operator, MMSI and call sign changes with the date they took effect; entries are never deleted, and a wrong entry is superseded with **Correct** and a reason. These are declared data; sanctions screening is not configured, so no screening result is shown.
5. Use **Retire** in the row menu or on the record page for a vessel that left service and write a reason; **Activate** reverses it. **Delete** permanently removes only a vessel that no record uses.
6. **Export** downloads the list as CSV.

## What the states mean
- **Active:** the vessel is in service.
- **Retired:** the vessel left service; its records and audit trail are kept.
- **Withheld:** the particulars are tied to a construction file you may not read.
- **—:** not entered yet or unknown; unknown never counts as "none" or 0.
- **Different IMO number in the regulatory profile:** the registry and the profile disagree; check which is correct. Neither is changed automatically.

## What you cannot do / caution
- A vessel that a record uses (a job, a certificate, a crew assignment and so on) cannot be deleted; retire it. A deletion is written to the action history.
- The kind (ship/tug) cannot change after creation.
- An IMO number whose check digit does not match is refused, and one IMO number can belong to only one vessel of your company.
- Registry particulars are declared values, not verified evidence: applicability uses the regulatory profile and tug planning uses the measured bollard pull.

## If something goes wrong
- **Someone else changed this record:** refresh and try again.
- **You are not allowed to do this:** contact your tenant administrator.
- **The check digit of this IMO number does not match:** compare the number with the certificate; a typing error is the usual cause.
- **Another vessel already has this IMO number:** find that vessel with the search box and correct the wrong record.

## Related pages
