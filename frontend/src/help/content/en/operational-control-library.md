---
key: operational-control-library
title: Operational controls
roles: [Regulatory / Assurance, DPA / HSEQ, Master]
permissions: [regulatory.draft.read, applicability.read, control.read, evidence.read, file.read]
related: [verification-gates, compliance-workspace, evidence-quality, regulatory-trace]
screenshots: []
reviewed: false
---
## What this page is for
This page lists all controls in use on one vessel: owner, frequency, linked evidence and recorded verification.

## Who uses it
- **Regulatory / Assurance:** to find controls without an owner or evidence.
- **DPA / HSEQ and Master:** to read which controls the vessel uses.

## Before you start
- You need permission to read requirements and sources (`regulatory.draft.read`).
- The vessel data also needs `applicability.read`, `control.read`, `evidence.read` and `file.read`.

## Step by step
1. Open the page and choose a vessel.
2. Look at the state, the owner and the frequency of each control.
3. Find controls without linked evidence.
4. Open the verification steps page to see what is missing for each requirement.

## What the states mean
- **Draft / In review / Approved / Published / Retired:** the recorded step of the control.
- **Verified by a person:** a person recorded a current verification. It is not an approval of an authority.

## What you cannot do / caution
- A control can be in this list without a linked requirement. The list does not show that the control is enough.
- A missing or unknown value does not mean compliant. The page gives no compliance verdict.
- The page only reads. It changes no record and gives no authority.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **There is no record in this view:** clear the filters. If the list is still empty, no record has been entered yet.

## Related pages
