---
key: imdg-control
title: IMDG cargo control
roles: [Master, Shore Operations, DPA / HSEQ]
permissions: [cargo.case.read, cargo.detail.read, cargo.logistics.read]
related: [cargo-applicability, bulk-cargo-readiness, dangerous-goods-response, voyage-live]
screenshots: []
reviewed: false
---
## What this page is for
This page shows the declarations, papers, observations on board and independent reviews of **packaged dangerous goods**. Files with an unknown form are listed here too.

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
1. Open the page, choose a ship and open a file.
2. Enter the UN number, the proper shipping name, the class and the packing group only if a paper states them.
3. Add the declaration, the manifest, the stowage plan and the other papers under **Papers and references**.
4. After the file is submitted, open one of the **Record an observation** steps: segregation, marks and labels, compatibility. Write what you saw and when.
5. A person who did not write the file opens **Review the classification**, chooses **Inconclusive** or **Rejected** and writes a reason.
6. Observations are reviewed in the same way: **Unknown** or **Not met**.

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

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You may not see the cargo details:** this does not mean that there are none; contact your tenant administrator (13.03 §10).
- **You cannot edit the file:** it links a voyage or document that is not open to you. Ask a person who has access.
- **The record changed meanwhile:** press **Refresh** and repeat the step.

## Related pages
