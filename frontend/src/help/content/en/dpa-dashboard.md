---
key: dpa-dashboard
title: DPA dashboard
roles: [DPA / HSEQ]
permissions: [directory.read]
related: [safety-events, command-bridge, document-compare, audit-ready]
screenshots: []
reviewed: false
---
## What this page is for
The DPA dashboard shows the work of the safety team: events that wait for triage, investigations that wait for a decision and open actions. The latest departure decisions are listed for information.

## Who uses it
- **DPA / HSE:** to handle the reports of the vessels without delay.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- Only the vessels you are authorised for are read.

## Step by step
1. Open the page. The time of the calculation is at the top.
2. In **Safety events that wait for triage**, press the name of a record and assess the event on the [Safety events & near misses](/app/safety-events) screen.
3. Look at the **Investigations that wait for a decision** section.
4. In **Open safety actions**, follow up the records marked **Overdue**.
5. When the work is done, come back and press **Refresh**.

## What the states mean
- **There is no open record in this list:** the source was read and no open record was found. This does not prove that there is no work to do.
- **This module has no record yet:** the state is unknown, not zero.
- **The source could not be read:** the list cannot be shown now. The code next to it names the reason.
- **Unassessed:** no person has set the severity of the event yet. This does not mean low.

## What you cannot do / caution
- The page changes no record and gives no authority. The lists are not a readiness, safety or fitness decision.
- There is no connected source for a DPA receipt. Do not assume from this screen that a message has arrived.
- Anonymous reports do not show the reporter, and nobody should guess who it was.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
