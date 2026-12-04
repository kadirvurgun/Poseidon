---
key: cargo-applicability
title: Cargo applicability
roles: [Master, Shore Operations, DPA / HSEQ]
permissions: [cargo.case.read, cargo.detail.read, cargo.logistics.read]
related: [imdg-control, bulk-cargo-readiness, dangerous-goods-response, vessel-type-hub]
screenshots: []
reviewed: false
---
## What this page is for
This page shows all **cargo files** of one ship. Each file keeps the declaration of one cargo, its papers, its voyage and its history. The page does not decide which cargo rule applies; the result stays **Not determined**.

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
1. Open the page and choose a ship. The recorded type and the IMO number of the ship are shown above.
2. Open **New cargo file**. Write the code, the name of the cargo, the form of the cargo and who declared it.
3. Copy the other values you know from the papers. Use **Add a row** for temperatures, amounts, packages, cargo units and papers.
4. Press **Save**. The file lists missing fields and papers that are not recorded.
5. When the declaration is complete, press **Submit**. An incomplete file can be submitted too, but what is missing stays visible.
6. To correct it, write a reason in **Start a correction**. A new version opens and the old one stays in the history.
7. If the file was opened by mistake, choose the cause in **Request withdrawal**. A person who did not write the file decides.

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
