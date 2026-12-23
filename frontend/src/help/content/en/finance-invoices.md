---
key: finance-invoices
title: Invoices and payments
roles: [Purchasing, Management, Technical Superintendent]
permissions: [finance.read, finance.invoice.write, finance.invoice.approve, finance.payment.write]
related: [purchase-orders, finance-budgets, supplier-portal-links, finance-settings]
screenshots: []
reviewed: false
---
## What this page is for
Record purchase invoices from suppliers and sales invoices to customers, compare a purchase invoice with its order and the goods received, have it approved and record the payments made.

## Who uses it
- **Person with the invoice writing right:** records the invoice.
- **Another person with the invoice approval right:** approves it for payment.
- **Person with the payment right:** records a payment once it has been made outside POSEIDON.

## Before you start
- Approve the base currency and the match tolerances in **Finance settings**. Without tolerances an invoice that differs from its order cannot be approved.
- For a purchase invoice the supplier and, where there is one, the purchase order must exist.

## Step by step
1. Choose the **Purchase invoices** or **Sales invoices** tab, then **New**.
2. Choose the supplier (and the order) or the customer, enter the issuer's invoice number, the dates and the lines with tax as written on the invoice. A draft may be incomplete. Save it.
3. Send it for approval. The page shows the three-way match of order, receipt and invoice.
4. Another person approves it. If the invoice does not match, the approver enters a reason.
5. When the money has been paid, choose **Record a payment** with the date, amount, method and reference. Record further payments until the invoice is paid.
6. A wrong payment is reversed with a reason. It is never deleted.

## What the states mean
- **Draft, Submitted:** not yet approved.
- **Approved:** may be paid; counts as actual in the budget.
- **Rejected, Cancelled:** kept for the record.
- **Unpaid, Partly paid, Paid, Overdue:** the payment state of an approved invoice.
- **Match: Matched, Within tolerance, Mismatch:** compared with the approved tolerances.
- **Match: Unknown:** the invoice differs and no approved tolerance says whether that is acceptable. Unknown is never shown as matched.

## What you cannot do / caution
- The person who recorded an invoice never approves it for payment. The same person under another account is detected and refused too.
- This check compares persons, so HR must link every account to its person first. An approver without an approved link is refused, and so is an invoice whose recorder has no approved link.
- Without the price right (`purchase.price.read`) the ordered price in the three-way match is shown as withheld, never as zero.
- An invoice accepted from the supplier portal counts as recorded by the person who accepted it.
- Payments are only records. POSEIDON has no bank integration and sends nothing to any bank.
- Totals in another currency are converted only with a recorded exchange rate; otherwise the amount is shown as unknown.
- POSEIDON is not a legal accounting ledger: no general ledger, journal entries or tax filing; tax is not calculated.

## If something goes wrong
- **Tolerances are not approved:** have **Finance settings** approved first.
- **A reason is needed:** the invoice does not match; enter why it is approved anyway.
- **An invoice with this number already exists:** open the existing invoice.
- **Payment above the outstanding amount or dated in the future:** correct the amount or the date.
- **The invoice has payments:** reverse them before cancelling the invoice.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
