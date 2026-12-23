---
key: risk-control-matrix
title: Risk control matrix
roles: [Crew, Master, DPA / HSEQ]
permissions: [hse.risk.read, hse.risk.approve]
related: [risk-assessment, risk-register, risk-periodic-review, tenant-configuration]
screenshots: []
reviewed: false
---
## What this page is for
Shows the hazards of one assessment against existing and proposed controls, with the initial and residual risk, as a matrix.

## Who uses it
- **Master, DPA / HSEQ:** read the lists (`hse.risk.read`).
- **Person with the risk approval right:** takes the review decision (`hse.risk.approve`).

## Before you start
- A vessel must be chosen.

## Step by step
1. Choose the vessel.
2. Choose the assessment.
3. Find hazards without an existing control in the marked rows.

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
