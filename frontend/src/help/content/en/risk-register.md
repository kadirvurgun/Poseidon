---
key: risk-register
title: Risk register
roles: [Crew, Master, DPA / HSEQ]
permissions: [hse.risk.read, hse.risk.approve]
related: [risk-assessment, risk-periodic-review, risk-control-matrix, tenant-configuration]
screenshots: []
reviewed: false
---
## What this page is for
Shows every risk assessment of the vessels you may read, with the highest residual risk and the review state, in one list.

## Who uses it
- **Master, DPA / HSEQ:** read the lists (`hse.risk.read`).
- **Person with the risk approval right:** takes the review decision (`hse.risk.approve`).

## Before you start
- The risk read right (`hse.risk.read`) is needed.

## Step by step
1. The list shows every vessel in your scope. Narrow it with the **Vessel** or state filter.
2. Press a row or **View**; exactly that assessment opens.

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
