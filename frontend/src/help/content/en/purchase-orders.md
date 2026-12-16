---
key: purchase-orders
title: Purchase orders
roles: [Purchasing, Technical Superintendent, Chief Engineer]
permissions: [purchase.read, purchase.price.read, purchase.buy, purchase.order.approve, stock.write]
related: [purchase-rfqs, purchase-approval-limits, stock-ledger, supplier-order-tracking]
screenshots: []
reviewed: false
---
## What this page is for
Make an order from the chosen quotations of one supplier, have it approved within the company limits and record what was delivered.

## Who uses it
- **Purchasing:** prepares the order and marks it as issued.
- **Approver with a limit:** approves the order.
- **Vessel or warehouse staff with the stock right:** record the goods receipt. They do not need the right to see prices; without it prices show **Withheld**.

## Before you start
- A supplier must be chosen in a request for quotation.
- Approval limits must be in force; see **Order approval limits**.

## Step by step
1. Choose **New** or **Make order** on the request for quotation, check the quantities and mark lines that need a material declaration (MD) or a supplier declaration of conformity (SDoC).
2. Submit the order for approval.
3. Another person approves it. The role limit must cover the sum of all orders of the same requisition, not only this one. The order shows that sum.
4. Send the order to the supplier yourself, then mark it as issued.
5. When goods arrive, record received and damaged quantities, the location and the reason for any difference.
6. Close the order when nothing more will come.

## What the states mean
- **Waiting for approval:** another person decides.
- **Issued:** somebody recorded that the supplier has the order.
- **Partly received:** some goods are still outstanding.
- **Received, Closed:** nothing more is expected.

## What you cannot do / caution
- The persons who wrote the requisition, recorded a quotation or an exchange rate, chose the supplier or wrote the order cannot approve it.
- A person who wrote or changed the order cannot record its receipt.
- Without approved limits nobody can approve an order.
- Revising an order removes its approval. Marking as issued checks the approval and the quotation again.
- Goods above the order are accepted only within the receipt tolerance of the approval limits. Anything more is recorded as a difference; it does not enter stock or value until a revised order is approved. When that order is issued, confirm **Take over goods above the order** once; a second receipt is refused.
- The order shows other open or recent orders of the vessel for the same item or supplier. This is information; nothing is refused because of it.
- Damaged goods are not added to stock and stay outstanding. Lines without a catalog item are not kept in stock.
- Amounts in different currencies are added only with a recorded exchange rate. Without one the approval is refused.

## If something goes wrong
- **No approval limits are in force:** ask for limits to be written and approved.
- **The total is above your limit:** ask a person with a higher limit.
- **The orders cannot be added in one currency:** record the missing exchange rate on the request for quotation.
- **The approval does not hold any more:** revise the order and have it approved again.
- **A location is needed:** choose where the catalog goods were put.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
