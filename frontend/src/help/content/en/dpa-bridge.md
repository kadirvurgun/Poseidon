---
key: dpa-bridge
title: DPA bridge
roles: [DPA / HSEQ]
permissions: [hse.safety_event.read, hse.risk.read, hse.moc.read]
related: [safety-command, masters-command, departure-signoff]
screenshots: []
reviewed: false
---
## What this page is for
Shows the safety steps that need an independent person or a decision ashore, with the recorded departure decisions of the Master.

## Who uses it
- **DPA / HSEQ:** to follow triage, investigation, review, verification and effectiveness steps.

## Before you start
- The safety event read permission (`hse.safety_event.read`) is needed.
- The page opens on the records of every vessel in your scope, with a **Vessel** column. Use the **Vessel** box above the list to see one vessel.
- Every record type needs its own read permission. A source you may not read shows **Access required**.

## Step by step
1. Choose a vessel if you want to see only that one.
2. Find the record by its next step and open the row.
3. Complete the step on the page of the record.
4. With one vessel chosen, read the departure decisions in **Master decisions** below the list.

## What the states mean
- **Master decisions:** the decision that the Master recorded. It is not a DPA decision or approval.
- **DPA acknowledgement:** the DPA has seen the latest decision. It approves nothing.
- **Owner and Verifier:** the account role of the person, never a name.

## What you cannot do / caution
- This page does not change a decision of the Master and records no approval for the DPA.
- **Shore support** shows the open requests of the ship with the position and the operational impact that were written there. Requests and the acknowledgement are recorded on **Emergency readiness**.
- Confidential reports are neither shown nor counted on this page. Only authorised people see them, on **Safety events & near misses**.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
