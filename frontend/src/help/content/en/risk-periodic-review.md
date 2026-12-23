---
key: risk-periodic-review
title: Periodic risk review
roles: [Crew, Master, DPA / HSEQ]
permissions: [hse.risk.read, hse.risk.approve]
related: [risk-assessment, risk-register, risk-control-matrix, tenant-configuration]
screenshots: []
reviewed: false
---
## What this page is for
Shows the review dates of approved risk assessments like a calendar and records the decision to re-confirm validity.

## Who uses it
- **Master, DPA / HSEQ:** read the lists (`hse.risk.read`).
- **Person with the risk approval right:** takes the review decision (`hse.risk.approve`).

## Before you start
- The risk approval right is needed for a decision.
- The company's risk review intervals must be approved.

## Step by step
1. Choose an assessment in the calendar.
2. Read the basis date, the interval and the residual risk.
3. Write the reason.
4. Press **Confirm validity** or **Revision needed**.

## What the states mean
- **Current / Coming up / Overdue:** review date by the company interval.
- **No interval:** the company approved no interval for this work type; the date is unknown and never counts as current.
- **Revision needed:** a person asked for the assessment to be rewritten.
- **Not assessed / No method:** the risk result is unknown.

## What you cannot do / caution
- Whoever wrote the assessment cannot review it.
- A review is no permit, no expert approval and no safety decision.
- The system never approves an assessment by itself.

## If something goes wrong
- **No approved review interval:** the risk review intervals must be approved under Configuration › Company rules.

## Related pages
