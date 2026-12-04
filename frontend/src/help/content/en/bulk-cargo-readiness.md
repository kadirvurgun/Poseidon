---
key: bulk-cargo-readiness
title: Bulk cargo readiness
roles: [Master, Shore Operations, DPA / HSEQ]
permissions: [cargo.case.read, cargo.detail.read, cargo.logistics.read]
related: [cargo-applicability, imdg-control, bulk-workspace, port-activity-sof]
screenshots: []
reviewed: false
---
## What this page is for
This page shows the declarations, sampling and laboratory papers, the loading plan and the stability paper of **solid bulk cargo and grain**. Files with an unknown form are listed here too.

## Who uses it
- **Master and ship officers:** to record what the cargo papers say and what they saw on board.
- **Shore operations:** to read the files and see what is missing.
- **DPA or another authorized person:** to review a file that other people wrote.

## Before you start
- You need `cargo.case.read` for the list, `cargo.detail.read` for the cargo details and `cargo.logistics.read` for the voyage and the cargo units.
- To write, you need `cargo.case.write` together with these three, and the ship must be in your editing scope.
- To record observations you need `cargo.observation.record`. The reviews need `cargo.classification.verify`, `cargo.observation.review` or `cargo.retraction.verify`.
- No ready-made role contains these permissions; the tenant administrator grants them.

## Step by step
1. Open the page, choose a ship and open **New cargo file**. The form of the cargo starts as **Solid bulk**.
2. Enter the bulk cargo schedule or the grain details as the paper states them.
3. Use **Add a row** for the papers: shipper's declaration, sampling paper, laboratory result, moisture content, transportable moisture limit, grain authorization, stability result, loading plan.
4. Write the lot, the method, the sampling time and the value on the paper with its unit.
5. Save and submit. Write what you saw on board in the observation **Condition of the bulk cargo** or **Grain plan**; the outcome of these can only be **Unknown**.
6. A person who did not write the file makes the review.

## What the states mean
- **Draft:** the file can be edited and may be incomplete.
- **Submitted:** the text is locked; observations and reviews are possible.
- **Withdrawal requested:** another person has to decide.
- **Withdrawn** and closed files stay in the history; nothing is deleted.
- **Unknown:** a source needed for a positive result is missing. It never means ready or not applicable.
- **Not ready:** a review ended with a negative result.

## What you cannot do / caution
- No positive result can be given: the product has no cargo rule set approved by an expert, no IMDG or IMSBC content and no segregation table.
- A person who wrote or submitted a version, or observed for the file, cannot review its observations.
- Leave an unknown value empty; do not write zero or a guess.
- A file cannot be closed while the linked voyage is under way.
- The moisture value is not compared with the transportable moisture limit. People decide on board, with the printed rules and approved tools, whether the cargo may be loaded.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You may not see the cargo details:** this does not mean that there are none; contact your tenant administrator (13.03 §10).
- **You cannot edit the file:** it links a voyage or document that is not open to you. Ask a person who has access.
- **The record changed meanwhile:** press **Refresh** and repeat the step.

## Related pages
