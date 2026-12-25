---
key: finance-settings
title: Finance settings
roles: [Tenant Admin, Management]
permissions: [finance.read, config.read, config.draft, config.approve]
related: [finance-invoices, finance-budgets, supplier-portal-links]
screenshots: []
reviewed: false
---
## What this page is for
Set the base currency, the price and quantity tolerances of invoice matching and how many days a supplier portal link stays valid. The settings are a company setting with versions.

## Who uses it
- **Person with the settings drafting right:** writes a version.
- **Another person with the settings approval right:** approves it.

## Before you start
- Agree the values inside your company first. POSEIDON has no default for any of them and suggests nothing.
- Both rights are needed for the whole company.

## Step by step
1. Choose **New** and enter a title and the basis, for example the company finance procedure.
2. Enter the base currency, the price tolerance and the quantity tolerance in percent, and the portal link lifetime in days. Leave a value empty if your company has not decided it. Save the draft.
3. Another person opens it and approves it with a reason. The earlier version is then replaced.
4. Withdraw a version with a reason if it should no longer apply.

## What the states mean
- **Draft:** has no effect yet.
- **Approved:** in force.
- **Replaced, Withdrawn:** kept for the record.
- **Not configured:** the value is empty. Empty never means zero.

## What you cannot do / caution
- The person who wrote a version cannot approve it.
- Without an approved tolerance an invoice that differs from its order is shown as **Unknown** and cannot be approved.
- Without an approved base currency totals are not converted. Without an approved link lifetime no portal link can be issued.
- Sample settings cannot be approved.
- POSEIDON is not a legal accounting ledger: these settings do not create a general ledger, journal entries or tax filings.

## If something goes wrong
- **There is already a draft:** edit or withdraw that draft first.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
