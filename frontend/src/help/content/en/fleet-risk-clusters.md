---
key: fleet-risk-clusters
title: Fleet risk patterns
roles: [DPA / HSEQ]
permissions: [hse.safety_event.read]
related: [safety-performance, fleet-learning, safety-events]
screenshots: []
reviewed: false
---
## What this page is for
Brings together the same event type or the same barrier reference seen on at least two vessels in the chosen period.

## Who uses it
- **DPA / HSEQ:** to decide which records should be reviewed together.

## Before you start
- The safety event read permission (`hse.safety_event.read`) is needed.
- You choose the period; at most 366 days. The end day is not included.

## Step by step
1. Choose the start and end date.
2. Press **Show**.
3. Open and read the events under a shared event type or barrier reference.
4. Write the outcome in your own review record.

## What the states mean
- **Same event type:** two or more vessels have an event record of this type.
- **Same barrier reference:** approved investigations point to the same barrier.

## What you cannot do / caution
- This is not a finding, a root cause or a risk score.
- Groups are sorted by name, not by size.
- No shared record does not show that there is no shared risk.
- Confidential reports are neither shown nor counted on this page. Only authorised people see them, on **Safety events & near misses**.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
