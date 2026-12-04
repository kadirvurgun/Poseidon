---
key: integration-events
title: Data exchange records
roles: [Tenant Admin, Support / Engineering, Regulatory / Assurance]
permissions: [import.read, assurance.inspection.read, audit.read, integration.run.read]
related: [integration-hub, connector-catalog, system-health]
screenshots: []
reviewed: false
---
## What this page is for
This page lists what the product recorded about incoming and outgoing data. It shows import files, reconciliation reports, inspection imports, offline changes, invitation e-mails and runs of connections.

The list **Runs of connections** shows each run of an approved connection with its state, its cause of failure and its number of attempts.

## Who uses it
- **Tenant Admin and Support / Engineering:** to find a file or message that did not complete.
- **Regulatory / Assurance:** to see the state of inspection imports and reconciliation reports.

## Before you start
- You need the read permission of at least one owning module. The runs of connections need `integration.run.read` and access to all vessels of the company.
- Each list shows only what you may read in that module.

## Step by step
1. Open the page. Choose a vessel, or leave the list on all vessels.
2. Open the list that you need, for example **Reconciliation reports**.
3. Read the state and the times of the record.
4. Press the name of the record to open the screen that owns it, and do the work there.
5. Press **Refresh** to read the lists again.

## What the states mean
- **Checked, not imported:** the file was read and checked. Nobody has imported it.
- **Imported:** the owning module saved the rows.
- **Conflict, a decision is needed:** the server did not apply your offline change. Decide on the conflict screen.
- **E-mail accepted by the mail server:** the mail server took the message. It does not prove that a person read it.
- **This module has no record yet:** the state is unknown, not zero.

## What you cannot do / caution
- You cannot send, repeat or delete anything on this page. Open the run to repeat it.
- **Your import files of this session** shows only your own files since you signed in. The files of other people are not shown.
- **Answers to your offline changes** shows only your own changes. Safety reports made offline are not in this list.
- An empty list does not prove that another system sent nothing.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
