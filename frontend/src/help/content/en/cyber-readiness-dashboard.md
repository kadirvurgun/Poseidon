---
key: cyber-readiness-dashboard
title: Fleet cyber readiness
roles: [DPA, Technical Superintendent, Tenant Admin]
permissions: [cyber.readiness.read]
related: [cyber-readiness, cyber-control, cyber-incident, dpa-dashboard]
screenshots: []
reviewed: false
---
## What this page is for
This page shows the result of the cyber records for **every ship you may see**, the controls that wait for review, the cyber cases, and the **systems of the companies** ashore.

## Who uses it
- **DPA and Technical Superintendent:** to see which ships need attention first.
- **Tenant Admin:** to keep the list of company systems, if this duty was given to the role.

## Before you start
- You need `cyber.readiness.read`. The company systems need `cyber.asset.read` and access to the whole organization; to change them you also need `cyber.asset.write` and management of the whole organization.
- A ship without any record is listed too.

## Step by step
1. Open the page and leave the list on all vessels.
2. In **Result of the cyber records**, start with the ships marked **Not met**, then read the reasons of the others.
3. Open a ship to see its own readiness page.
4. In **Systems of the companies**, open **New system** to add a shore system. Choose the company, write a code and a name, and press **Save**.
5. When a system is no longer used, open it, write a reason and choose **Retire**. The history stays.

## What the states mean
- **Met:** every point of the approved company list is covered by verified and recent records.
- **Not met:** at least one known problem is recorded.
- **Unknown:** records are missing or not verified. A ship without records is always unknown.

## What you cannot do / caution
- The page gives no score and no ranking of ships, and it releases nothing.
- Do not write passwords, keys or network addresses. The server refuses them.
- Company systems do not appear in the list of a ship.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **The company systems are missing:** choose all vessels, and check that your access covers the whole organization.

## Related pages
