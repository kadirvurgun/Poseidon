---
key: safety-inbox
title: My safety inbox
roles: [Master, DPA / HSEQ, Crew / OOW / Engineer]
permissions: [hse.safety_event.read, hse.safety_event.report, hse.risk.read, hse.moc.read, defect.read]
related: [safety-workspace, safety-command, safety-events]
screenshots: []
reviewed: false
---
## What this page is for
Collects the **next steps that you may take** in the safety records of the chosen vessel: events, corrective actions, risk assessments and changes.

## Who uses it
- **Master, DPA / HSEQ and crew:** to find the step that waits for them.

## Before you start
- The page opens on your own waiting steps on every vessel in your scope, with a **Vessel** column. Filter that column, or choose a vessel at the top, to see only one vessel.
- Every record type needs its own read permission. A source you may not read shows **Access required**.

## Step by step
1. Choose a vessel if you want to see only that one.
2. Narrow the list with the filter of the **Source** column.
3. Press a row or **View**; the record opens on its own page.
4. Complete the step on that page.

## What the states mean
- **Your step:** the rules of the record allow you to take this step.
- **Overdue:** an open action past its due date.
- **Only your own records are shown:** you only have the reporting permission.

## What you cannot do / caution
- A prepared change whose only open item is the impact calculation waits for that calculation. It is nobody's next step.
- An empty list does not say that the ship has no open safety matter.
- Defects are not assigned to a person and are not listed here; see **Safety command**.
- No decision is taken on this page.
- Confidential reports are neither shown nor counted on this page. Only authorised people see them, on **Safety events & near misses**.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
