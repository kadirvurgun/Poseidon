---
key: integration-hub
title: Integration hub
roles: [Tenant Admin, Support / Engineering, Regulatory / Assurance]
permissions: [import.read, assurance.inspection.read, audit.read]
related: [industry-assurance, system-health, user-admin]
screenshots: []
reviewed: false
---
## What this page is for
This page lists the data that came in from other systems and waits for a person. It also shows e-mail and notification problems. **It does not show the status of a connection.**

## Who uses it
- **Tenant Admin and Support / Engineering:** to find failed e-mails and a late notification service.
- **Regulatory / Assurance:** to find inspection imports that wait for review.

## Before you start
- You need the read permission of at least one of these sources: data reconciliation, inspections or system health.
- The page shows only records that you may already read in the module that owns them.

## Step by step
1. Open the page. Choose a vessel, or leave the list on all vessels.
2. In **Reconciliation reports that wait for sign-off**, start with the oldest report.
3. In **Inspection imports that wait for review**, open the inspection.
4. In **Invitation e-mails that were not sent**, read the error code if the list is on your page.
5. Press the name of a record to open the screen that owns it, and do the work there.
6. Come back to the page and press **Refresh**.

## What the states mean
- **Awaiting sign-off:** the data owner has not signed the report.
- **Awaiting review:** another person must accept or reject the import.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.

## What you cannot do / caution
- The product has no connector, field mapping or event log records. The page cannot say that an integration works.
- The page only reads. It changes no record and gives no authority.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
