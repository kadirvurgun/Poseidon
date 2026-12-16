---
key: purchase-rfqs
title: Requests for quotation
roles: [Purchasing, Technical Superintendent]
permissions: [purchase.read, purchase.price.read, purchase.buy]
related: [purchase-requisitions, purchase-orders, supplier-master]
screenshots: []
reviewed: false
---
## What this page is for
Ask several suppliers for the same lines, record their quotations, compare them side by side and choose a supplier per line.

## Who uses it
- **Purchasing:** prepares the request, records quotations and chooses.
- **Readers with the right to see prices:** view the comparison. Without it quotations are withheld.

## Before you start
- The requisition must be approved and the suppliers must be active.
- You need the buying right and edit access to the vessel.

## Step by step
1. Choose **New**, then the approved requisition, the lines and the suppliers. Choose a currency to compare in.
2. Send the request to the suppliers yourself, then mark it as sent. The system sends nothing.
3. Record each quotation: reference, currency, valid until, and per line the unit price and the lead time.
4. If quotations are in different currencies, record an exchange rate with its date and source.
5. Choose a supplier for each line. Any choice other than the lowest comparable price needs a reason.
6. Choose **Make order** for each chosen supplier.

## What the states mean
- **Lowest:** the lowest price among the quotations that can be compared.
- **Cannot be compared: no exchange rate:** the price is in another currency and no rate was recorded.
- **Expired:** the validity date has passed; the quotation cannot be chosen.

## What you cannot do / caution
- The system never chooses a supplier and never looks up an exchange rate.
- A recorded quotation cannot be changed; record a newer one. A wrong exchange rate is corrected with **Correct** and a reason; the old rate stays in the list and the two currencies stay the same.
- Whoever recorded a quotation or a rate cannot approve the order.
- When some quotations cannot be compared, a reason is needed even for the lowest one.

## If something goes wrong
- **A reason is needed:** write why this quotation was chosen.
- **The quotation has expired:** record a new quotation of the supplier.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
