---
key: safety-workspace
title: Safety workspace
roles: [Master, DPA / HSEQ]
permissions: [hse.safety_event.read, hse.safety_event.report, hse.risk.read, defect.read]
related: [safety-inbox, safety-command, safety-events, risk-assessment, high-risk-work]
screenshots: []
reviewed: false
---
## What this page is for
Shows the safety sources of the vessel as separate boxes and opens the page of each one.

## Who uses it
- **Master and DPA / HSEQ:** to see which source can be read and to go to its page.

## Before you start
- Choose a vessel first. Without a vessel the page only shows the vessel list.
- Every record type needs its own read permission. A source you may not read shows **Access required**.

## Step by step
1. Choose the vessel.
2. Read the state of the source in its box.
3. Go to its page with **Open source record**.

## What the states mean
- **Readable:** the source was read. It does not say good or ready.
- **Source unavailable:** the records could not be read; the value is unknown.
- **Access required:** you may not read this source.

## What you cannot do / caution
- The sources are not merged into one readiness result and no record count is shown.
- Management of change records are not held in this product version. Their entry under **Not held in this product** does not mean that there is no change.
- Confidential reports are neither shown nor counted on this page. Only authorised people see them, on **Safety events & near misses**.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
