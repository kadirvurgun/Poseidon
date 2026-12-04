---
key: production-readiness
title: Go-live check
roles: [Product Owner, Support / Engineering, Tenant Admin]
permissions: [uat.read, pilot.gate.read]
related: [role-uat, pilot-gate, pilot-mode, system-health]
screenshots: []
reviewed: false
---
## What this page is for
This page lists the recorded open points before going live: acceptance findings, test runs, support items and the notification service. **It does not approve going live and calculates no result.**

## Who uses it
- **Product Owner:** to see what is open before the human decision.
- **Support / Engineering and Tenant Admin:** to find support items that are not ready.

## Before you start
- You need acceptance test read (`uat.read`) or pilot gate read (`pilot.gate.read`) permission, and access to the whole company.
- The page shows only records that you may already read in the module that owns them.

## Step by step
1. Open the page. It covers the whole company and needs no vessel selection.
2. In **Open acceptance test findings**, start with the **Blocker** rows.
3. In **Test runs that wait for attestation**, open the oldest run.
4. In **Support items that are not ready**, check every item. "At least" means that some items were never marked.
5. Open the pilot gate screen for the complete review and the human decision.
6. Press the name of a record to open the screen that owns it, and do the work there.
7. Come back to the page and press **Refresh**.

## What the states mean
- **Not ready:** a person marked the support item as not ready.
- **GO / NO-GO / Conditional GO:** a decision that a person recorded. Its current validity is not checked here.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.

## What you cannot do / caution
- The product has no release, backup or restore test records. An empty list does not mean that the system can go live.
- The page only reads. It changes no record and gives no authority.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
