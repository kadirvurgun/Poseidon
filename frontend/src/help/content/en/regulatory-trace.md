---
key: regulatory-trace
title: Regulatory traceability
roles: [Regulatory / Assurance, DPA / HSEQ, Auditor]
permissions: [regulatory.draft.read]
related: [audit-ready, regulatory-library, regulatory-versioning]
screenshots: []
reviewed: false
---
## What this page is for
The traceability page shows the open trace of each requirement: source revision, applicability, control, number of evidence records and last human verification.

## Who uses it
- **Regulatory / Assurance:** to find what is missing in the requirement, source and control records.
- **DPA / HSEQ:** to review the requirement and control trace of a vessel.
- **Auditor:** to follow the path from a requirement to its evidence in an audit.

## Before you start
- You need permission to read requirements and sources (`regulatory.draft.read`) and a read scope for all vessels.
- For the applicability and controls of a vessel you also need the read permissions for controls, evidence, files and applicability.

## Step by step
1. Open the page. The time of the reading is at the top.
2. Choose a vessel in **Vessel**. Applicability and controls are read only for the chosen vessel.
3. Narrow the list to one code with **Instrument group**, or type a word in **Search** and press **Apply**.
4. Compare the pinned source revision with the current revision.
5. On the control, look at **Last human verification** and **Linked evidence records**.

## What the states mean
- **Not recorded:** there is no record in this field; it does not say that the work was done or not done.
- **Control linked, not verified:** a control record exists, but there is no current human verification.
- **A person verified the linked controls:** a current human verification is recorded on every linked control. Effectiveness can still be unknown.
- **Not assessed:** there is no valid applicability result for this requirement. The state is unknown.

## What you cannot do / caution
- At most five controls are shown for one requirement. The rest are in the compliance passport.
- The page only reads and changes no record. It gives no compliance verdict and does not replace the decision of an expert or an authority.
- A missing or unknown value does not mean compliant.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **There is no record in this view:** clear the filters. If the list is still empty, no record has been entered yet.

## Related pages
