---
key: vessel-dashboard
title: Vessel overview
roles: [Master, Shore Operations, Technical Superintendent]
permissions: [directory.read]
related: [fleet-dashboard, pms-command-center, certificate-command-center, safety-events]
screenshots: []
reviewed: false
---
## What this page is for
The vessel overview shows the operational, technical and assurance records of one vessel in **separate sections**. The recorded company and IMO number are at the top. No single "vessel status" is calculated; every section speaks for its own source.

## Who uses it
- **Master:** to see the open records of the own vessel together.
- **Shore Operations / Technical Superintendent:** to look at a vessel before a visit or a call.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- The page opens for one vessel. No vessel is selected for you.

## Step by step
1. Open the page and choose a vessel in the list. Press **Select another vessel** to change it.
2. Check the **Company** and **IMO** information at the top.
3. On an indicator, press **Open source list** to go to its list.
4. In the sections, press the name of a record to open the screen that owns it.
5. When the work is done, come back and press **Refresh**.

## What the states mean
- **There is no open record in this list:** the source was read and no open record was found. This does not prove that there is no work to do.
- **This module has no record yet:** the state is unknown, not zero.
- **The source could not be read:** the list cannot be shown now. The code next to it names the reason.
- **Not recorded:** the information was not entered for this vessel.
- **Access required:** the information exists or may exist, but your role cannot see it.

## What you cannot do / caution
- The page changes no record and gives no authority. The lists are not a readiness, safety or fitness decision.
- An empty section does not show that the other sections have no problem.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
