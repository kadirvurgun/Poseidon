---
key: safety-barrier-health
title: Safety barriers
roles: [DPA / HSEQ, Master]
permissions: [hse.risk.read, hse.safety_event.read, defect.read]
related: [risk-assessment, safety-events, safety-command]
screenshots: []
reviewed: false
---
## What this page is for
Shows the barrier references written in risk assessments, their controls and how barriers performed in approved investigations. The **Control effectiveness** detail screen opens from here.

## Who uses it
- **DPA / HSEQ and Master:** to see where a barrier is used and what was observed before.

## Before you start
- The page opens on the barriers of every vessel in your scope, with a **Vessel** column. Filter that column, or choose a vessel at the top, to see only one vessel.
- Every record type needs its own read permission. A source you may not read shows **Access required**.

## Step by step
1. Choose a vessel if you want to see only that one.
2. Press a row; the barrier opens beside the list with its risk assessments, controls and observations.
3. Open the event from the event number of an observation.
4. Use **Control effectiveness** to see the effectiveness reviews of actions and defect corrections.

## What the states mean
- **Condition: Unknown:** no barrier test, performance standard or impairment record exists in this product. This is so for every barrier.
- **Observed barriers without a barrier reference:** named in an investigation but not linked to a risk assessment.
- **Effective / Not effective / Inconclusive:** a dated review by a person. **Pending** has no review yet.

## What you cannot do / caution
- A past observation does not show that the barrier works today.
- No score or health percentage is produced for a barrier.
- Confidential reports are neither shown nor counted on this page. Only authorised people see them, on **Safety events & near misses**.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
