---
key: system-lookups
title: Code lists and added fields
roles: [Tenant Admin, DPA / HSEQ]
permissions: [config.read, config.draft, config.approve]
related: [tenant-configuration, management-of-change, permission-matrix]
screenshots: []
reviewed: false
---
## What this page is for
It manages the choice lists your company uses in forms (code lists) and the fields added to forms without code (added fields). Today the management of change form accepts added fields.

## Who uses it
- **Tenant administrator:** prepares lists and added fields as drafts.
- **Another person with the approval right:** publishes the draft.

## Before you start
- Reading needs `config.read`, a draft `config.draft`, publication `config.approve`.
- The person who prepared a draft cannot publish the same draft.

## Step by step
1. On **Code lists**, enter a list code with **New**, or open an existing list and press **Edit**. An opened row is read-only first.
2. Enter the list name and the values (code, display name, order, active) and press **Save draft**.
3. Another authorised person writes a reason and presses **Publish**, optionally choosing when it takes effect.
4. On **Added fields**, add fields to the form: type (text, number, date, choice, yes/no), required, order and the list of a choice.
5. Another person publishes the added fields too. After publication the fields appear on the form.

## What the states mean
- **In force:** the version forms use today.
- **Takes effect at a later date:** published, its start has not come; the earlier version applies.
- **Draft open:** a next version is being prepared and is not published.
- **In use:** records use this code or field; it can only be made inactive.
- **Product definitions:** lists that come with the product; they cannot be changed here.

## What you cannot do / caution
- A code that records use is never deleted, only made inactive; older records keep showing their old name.
- The list itself is not deleted: records refer to the version they used. An unpublished draft is withdrawn with a reason.
- The code, type and list of a published field never change.
- These lists are company settings; they are not a regulatory catalogue or an expert approval.

## If something goes wrong
- **You cannot publish a draft you prepared:** ask another authorised person to publish it.
- **The list used is not published:** publish the list first, then the added fields.
- **This record changed while you were editing:** refresh the page and try again.

## Related pages
