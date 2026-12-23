---
key: safety-command
title: Safety command
roles: [DPA / HSEQ, Master]
permissions: [hse.safety_event.read, hse.safety_event.report, hse.risk.read, hse.moc.read, defect.read]
related: [safety-inbox, dpa-bridge, masters-command]
screenshots: []
reviewed: false
---
## What this page is for
Lists **all open** safety events, actions, risk assessments, changes and defects of the vessels with their next step.

## Who uses it
- **DPA / HSEQ and Master:** to see every open matter.

## Before you start
- The page opens on the records of every vessel in your scope, with a **Vessel** column. Use the **Vessel** box above the list to see one vessel.
- Every record type needs its own read permission. A source you may not read shows **Access required**.

## Step by step
1. Choose a vessel if you want to see only that one.
2. Read the warnings about unread sources above the list.
3. Find the record with the **Source** filter or the **Search** box.
4. Open the row; the record opens on its own page.

## What the states mean
- **Order:** overdue first, then the earliest due date, then the oldest record. There is no severity score.
- **Owner, Verifier, Requirement and Evidence files:** come from the safety action and the approved investigation. People are shown by their account role. An empty cell means not recorded.
- **Not held in this product:** fields without a record or connected source. They are unknown, not empty or zero.

## What you cannot do / caution
- A prepared change whose only open item is the impact calculation waits for that calculation. It is nobody's next step.
- The list is incomplete while a source cannot be read.
- No decision is taken and no record is changed on this page.
- Confidential reports are neither shown nor counted on this page. Only authorised people see them, on **Safety events & near misses**.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
