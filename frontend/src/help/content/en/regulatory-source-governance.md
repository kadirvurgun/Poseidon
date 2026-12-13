---
key: regulatory-source-governance
title: Regulatory source governance
roles: [Regulatory / Assurance, DPA / HSEQ]
permissions: [regulatory.draft.read]
related: [sources, regulatory-versioning, regulatory-corpus]
screenshots: []
reviewed: false
---
## What this page is for
Source governance shows the authority, edition, use and qualification state of each declared source.

## Who uses it
- **Regulatory / Assurance:** to find what is missing in the requirement, source and control records.
- **DPA / HSEQ:** to review the requirement and control trace of a vessel.

## Before you start
- You need permission to read requirements and sources (`regulatory.draft.read`) and a read scope for all vessels.

## Step by step
1. Open the page. The time of the reading is at the top.
2. Type a word in **Search** and press **Apply**.
3. In **Uses**, look at the number of requirements on an older revision.
4. Open the revisions of the source with **Version history**.
5. To correct a source, press its name. It is edited on the source draft screen.

## What the states mean
- **Draft:** the record is not qualified; it waits for an expert review.
- **Rule lifecycle (RAD-015):** Draft → Approved in principle → Formally adopted → Awaiting entry into force → In force. A rule moves one step at a time; every step after draft needs an evidence source locator and a note and is recorded by a different person than the previous step. Formal adoption needs a linked primary text of the issuing body; without it a record stops at Approved in principle. Only a rule **In force** can create mandatory controls. This is a recorded software qualification, not a legal status.
- **Missing:** the field is not declared on the source.
- **Source freshness is unknown:** no freshness policy is configured; no source is marked as up to date.

## What you cannot do / caution
- Regulation text is not uploaded or stored. Only source details such as title, authority, reference and edition are kept.
- The page only reads and changes no record. It gives no compliance verdict and does not replace the decision of an expert or an authority.
- A missing or unknown value does not mean compliant.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **There is no record in this view:** clear the filters. If the list is still empty, no record has been entered yet.

## Related pages
