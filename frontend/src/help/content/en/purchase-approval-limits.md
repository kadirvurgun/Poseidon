---
key: purchase-approval-limits
title: Order approval limits
roles: [Tenant Admin, Management]
permissions: [purchase.read, purchase.price.read, config.read, config.draft, config.approve]
related: [purchase-orders, supplier-master]
screenshots: []
reviewed: false
---
## What this page is for
Set up to which amount each role may approve purchase orders, for all vessels or for one vessel. The limits are a company setting with versions.

## Who uses it
- **Person with the settings drafting right:** writes the limits.
- **Another person with the settings approval right:** approves them.

## Before you start
- Both rights are needed for the whole company.
- Agree the limits inside your company first. The system does not suggest amounts.

## Step by step
1. Choose **New** and enter a title and the basis, for example the company procedure.
2. Add a line per role, vessel and currency with the highest amount.
3. If receipts may accept more than ordered, enter the receipt tolerance in percent. Empty means nothing above the order. Save the draft.
4. Another person opens it and approves it with a reason. The earlier limits are then replaced.
5. Withdraw the limits with a reason if they should no longer apply.

## What the states mean
- **Draft:** has no effect yet.
- **Approved:** in force; orders are checked against it.
- **Replaced, Withdrawn:** kept for the record.

## What you cannot do / caution
- The person who wrote the limits cannot approve them.
- Without approved limits nobody can approve an order.
- A limit for one vessel replaces the general limit of the same role and currency.
- The limit is compared with the sum of all orders of one requisition. Orders in another currency are converted with a recorded exchange rate; without one the approval is refused.
- Sample limits cannot be approved.

## If something goes wrong
- **There is already a draft:** edit or withdraw that draft first.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
