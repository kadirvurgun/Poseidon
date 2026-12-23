---
key: finance-budgets
title: Budgets
roles: [Management, Technical Superintendent, Purchasing]
permissions: [finance.read, finance.budget.write, finance.budget.approve]
related: [finance-invoices, purchase-orders, finance-settings]
screenshots: []
reviewed: false
---
## What this page is for
Plan the money of one year for one cost centre and one vessel or the office, by month and category, and see how much of it is already committed by orders and spent by approved invoices.

## Who uses it
- **Person with the budget writing right:** prepares the budget.
- **Another person with the budget approval right:** approves it.
- **Readers:** follow planned, committed, actual and remaining amounts.

## Before you start
- Approve the base currency in **Finance settings**. Without it amounts in other currencies are not converted.
- Agree the cost centres and categories inside your company.

## Step by step
1. Choose **New**, then the vessel or the office, the year and the cost centre.
2. Add a line per month and category with the planned amount. Save the draft.
3. Send it for approval. Another person approves or returns it with a reason.
4. To change an approved budget choose **New version**. The year and the cost centre stay the same; the new version replaces the old one once it is approved.

## What the states mean
- **Draft, Submitted:** not yet in force.
- **Approved:** the budget in force for this year, cost centre and vessel.
- **Rejected, Replaced, Withdrawn:** kept for the record.
- **Unknown:** some invoices are in another currency without a recorded exchange rate. Their amount is unknown, not zero.

## What you cannot do / caution
- The person who wrote a budget cannot approve it.
- Only one open or approved budget exists per year, cost centre and vessel. Change it as a new version.
- Actual comes only from approved purchase invoices; committed only from approved orders not yet invoiced.
- Approval compares persons through HR account links: the approver and every author need an approved link, and no author may be the same person as the approver.
- Committed spend comes from order prices. Without the price right (`purchase.price.read`) committed, remaining and percent used are shown as withheld, never as zero.
- The example budget of the demo data cannot be submitted or approved until someone changes and saves it.
- POSEIDON is not a legal accounting ledger: no general ledger, journal entries or tax filing.

## If something goes wrong
- **There is already an open or approved budget:** open it and choose **New version**.
- **Unknown amounts:** record the missing exchange rate on the invoice or approve the base currency.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
