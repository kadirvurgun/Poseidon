---
key: emission-factors
title: Emission factors
roles: [Regulatory / Assurance, Tenant Admin]
permissions: [config.read, config.draft, config.approve]
related: [emissions, emission-applicability]
screenshots: []
reviewed: false
---
## What this page is for
The page keeps the factor sets that the energy and emission figures use: fuel emission factors, CII reference lines and rating boundaries, CII reduction factors, and the EU ETS and FuelEU Maritime parameters. Every value names its source.

## Who uses it
- **Regulatory / Assurance:** drafts a set, compares it with the text in force and asks a second person to approve it.
- **Tenant Admin:** reads the sets and their history.

## Before you start
- Drafting needs the draft permission; approving needs the approval permission. Nobody approves a set that he or she wrote, also not with another account: HR must link every account to a person, and an account without a link can neither approve nor have its draft approved.
- The proposal offered for each kind is a draft with source citations. It is not approved by the product.

## Step by step
1. Choose **New draft from the proposal** under a kind. Only one draft of a kind is open at a time.
2. Compare every value with the cited text and correct it. Fill the empty values; an empty value stays missing and is never taken as zero.
3. Save. The record shows what is still missing before approval.
4. A second person opens the draft and chooses **Approve**. The approved set of that kind is replaced and stays readable.
5. A set can be withdrawn with a reason.

## What the states mean
- **Draft:** not used by any figure.
- **Approved:** the only set of its kind that the figures use.
- **Replaced:** a newer approved version took its place.

## What you cannot do / caution
- An approved set is not edited. Draft a new version instead.
- The product never fills or approves a value itself.
- The proposed CII reference lines leave the value a of LNG carriers below 65,000 DWT empty: MEPC.353(78) reads 14779E10, the INTERTANKO figures to MEPC 82 imply 14479E10. The approver reads both and enters the value.

## If something goes wrong
- **A draft of this kind is already open:** complete or withdraw that draft first.
- **The factor set is not complete:** fill the list "Missing".

## Related pages
