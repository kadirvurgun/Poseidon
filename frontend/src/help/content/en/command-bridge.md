---
key: command-bridge
title: Command bridge
roles: [Master, Shore Operations, DPA / HSEQ]
permissions: [directory.read]
related: [departure-signoff, safety-events, master-dashboard, dpa-dashboard]
screenshots: []
reviewed: false
---
## What this page is for
The command bridge lets the Master and the shore team look at **the same records** of one vessel: the latest decisions, open safety events and actions. This version only reads; no message, support request or approval is sent from the screen.

## Who uses it
- **Master:** to know which records the shore can see.
- **DPA / HSE and Shore Operations:** to follow the recorded state of the vessel during an event.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- The page opens for one vessel. No vessel is selected for you.

## Step by step
1. Open the page and choose a vessel in the list. Press **Select another vessel** to change it.
2. In the **Operations** section, look at the recorded departure and tug decisions.
3. In the **Assurance and safety** section, check the open events and actions. Press the name of a record for its detail.
4. When the work is done, come back and press **Refresh**.

## What the states mean
- **There is no open record in this list:** the source was read and no open record was found. This does not prove that there is no work to do.
- **This module has no record yet:** the state is unknown, not zero.
- **The source could not be read:** the list cannot be shown now. The code next to it names the reason.
- **The source of this information is not configured:** the product has no connected source for a coordination case, shore support, DPA receipt or vessel position.

## What you cannot do / caution
- The page changes no record and gives no authority. The lists are not a readiness, safety or fitness decision.
- Do not use this screen as a means of communication in an emergency. Follow the emergency communication procedure of your company.
- A user ashore cannot change a decision of the Master.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
