---
key: purchase-orders
title: Purchase orders
roles: [Purchasing, Technical Superintendent, Chief Engineer]
permissions: [purchase.read, purchase.buy, purchase.order.approve, stock.write]
related: [purchase-rfqs, purchase-approval-limits, stock-ledger, supplier-order-tracking]
screenshots: []
reviewed: false
---
## What this page is for
Make an order from the chosen quotations of one supplier, have it approved within the company limits and record what was delivered.

## Who uses it
- **Purchasing:** prepares the order and marks it as issued.
- **Approver with a limit:** approves the order.
- **Vessel or warehouse staff with the stock right:** record the goods receipt.

## Before you start
- A supplier must be chosen in a request for quotation.
- Approval limits must be in force; see **Order approval limits**.

## Step by step
1. Choose **New** or **Make order** on the request for quotation, check the quantities and mark lines that need a material declaration (MD) or a supplier declaration of conformity (SDoC).
2. Submit the order for approval.
3. Another person approves it. The role limit must cover the total in the currency of the order.
4. Send the order to the supplier yourself, then mark it as issued.
5. When goods arrive, record received and damaged quantities, the location and the reason for any difference.
6. Close the order when nothing more will come.

## What the states mean
- **Waiting for approval:** another person decides.
- **Issued:** somebody recorded that the supplier has the order.
- **Partly received:** some goods are still outstanding.
- **Received, Closed:** nothing more is expected.

## What you cannot do / caution
- The persons who wrote the requisition, chose the supplier or wrote the order cannot approve it.
- Without approved limits nobody can approve an order.
- Revising an order removes its approval.
- Damaged goods are not added to stock and stay outstanding. Lines without a catalog item are not kept in stock.
- Amounts in different currencies are never added together.

## If something goes wrong
- **No approval limits are in force:** ask for limits to be written and approved.
- **The total is above your limit:** ask a person with a higher limit.
- **A location is needed:** choose where the catalog goods were put.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
