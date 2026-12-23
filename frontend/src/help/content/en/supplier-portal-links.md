---
key: supplier-portal-links
title: Supplier portal
roles: [Purchasing, Management]
permissions: [supplier.portal.manage, purchase.read]
related: [supplier-master, purchase-rfqs, finance-invoices, finance-settings]
screenshots: []
reviewed: false
---
## What this page is for
Give one supplier a time-limited link through which it sends quotations for your requests for quotation and invoices for your orders, and decide what it sent. The supplier opens the public **Supplier portal** page with the link and needs no account.

## Who uses it
- **Person with the supplier portal right:** issues and revokes links and accepts or declines what suppliers sent.
- **Supplier:** opens the link, sees its open requests for quotation and orders, and sends a quotation or an invoice.

## Before you start
- Approve the portal link lifetime in **Finance settings**. Without it no link can be issued.
- The supplier must exist in **Supplier master**.

## Step by step
1. On the **Links** tab choose **Issue a portal link**, the supplier, the number of days and whether it may send quotations, invoices or both.
2. Copy the address that appears and send it to the supplier yourself. It is shown only once.
3. The supplier opens the address. The link is read from the part after # and is not sent to the server in the address.
4. On the **Submissions** tab open what arrived. Accepting a quotation records it on the request for quotation; accepting an invoice creates an invoice draft that you check and send for approval.
5. Decline with a reason if the submission is wrong. Revoke a link with a reason when it should no longer work.

## What the states mean
- **Link: Valid, Expired, Revoked.**
- **Submission: Waiting for decision:** does not count yet.
- **Accepted:** has become a quotation or an invoice draft.
- **Declined:** kept for the record; the supplier sees the reason.

## What you cannot do / caution
- A link is valid only for the one supplier it was issued for and only until its end date. It can be revoked at any time.
- Only a fingerprint (hash) of the link secret is stored; the address cannot be shown again. Issue a new link if it is lost.
- What a supplier sends counts only after a person in your company has accepted it.
- Whoever accepts an invoice counts as its recorder and cannot approve it for payment.
- An invalid, expired or revoked link shows the supplier one neutral message; it does not say which.

## If something goes wrong
- **The link lifetime is not configured:** have **Finance settings** approved.
- **The supplier says the link does not work:** check that it is valid; issue a new one if needed.
- **The request for quotation is closed or the order cannot be invoiced:** the supplier cannot send for it.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
