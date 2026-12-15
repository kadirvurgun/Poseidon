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
- For a positive result the company needs an approved **Cargo rule set** on the **Company rules** tab of **Parameters and system definitions**, and the rule must name the reviewer for the step.

## Step by step
1. Press **New** and choose the ship if asked; for a recorded file open its row. The form of the cargo starts as **Solid bulk** in a new file.
2. Enter the bulk cargo schedule or the grain details as the paper states them.
3. Use **Add a row** for the papers: shipper's declaration, sampling paper, laboratory result, moisture content, transportable moisture limit, grain authorization, stability result, loading plan.
4. Write the lot, the method, the sampling time and the value on the paper with its unit.
5. Save and submit. Write what you saw on board in the observation **Condition of the bulk cargo** or **Grain plan**; without an approved cargo rule set the outcome of these can only be **Unknown**.
6. A person who did not write the file makes the review. With an approved cargo rule set, a person named in it can confirm the classification and accept a check as passed.

## What the states mean
- **Draft:** the file can be edited and may be incomplete.
- **Submitted:** the text is locked; observations and reviews are possible.
- **Withdrawal requested:** another person has to decide.
- **Withdrawn** and closed files stay in the history; nothing is deleted.
- **Unknown:** something is open. The reasons are listed in the file. It never means ready or not applicable.
- **Ready:** the file meets the cargo rule set of the company until the shown time. It releases no cargo operation and no voyage.
- **Not ready:** a review ended with a negative result.

## What you cannot do / caution
- The product holds no IMDG or IMSBC content and no segregation table. Check these in the publications on board; the rule set of the company is not an expert approval.
- After a new version of the rule set, or when the time is over, the file is **Unknown** again until people decided again.
- A failed check stays **Not ready**, also after a correction, until the same check was accepted. A review with **Unknown** clears nothing. A rejected classification stays until the new version was reviewed.
- Every recorded check that nobody accepted stops **Ready**, also when the rule set does not require it.
- A required paper needs an end date, or **Has no end date** when the paper says so. A linked document counts only while it is in force.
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
