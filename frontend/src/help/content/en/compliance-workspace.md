---
key: compliance-workspace
title: Compliance workspace
roles: [Regulatory / Assurance, DPA / HSEQ, Master]
permissions: [regulatory.draft.read]
related: [applicability, regulatory-trace, regulatory-review]
screenshots: []
reviewed: false
---
## What this page is for
The compliance workspace is for one vessel. The declared vessel profile, the applicability counts and the requirement list are on one page.

## Who uses it
- **Regulatory / Assurance:** to find what is missing in the requirement, source and control records.
- **DPA / HSEQ:** to review the requirement and control trace of a vessel.
- **Master:** to see the requirements and controls recorded for the vessel.

## Before you start
- You need permission to read requirements and sources (`regulatory.draft.read`) and a read scope for all vessels.
- For the applicability and controls of a vessel you also need the read permissions for controls, evidence, files and applicability.

## Step by step
1. Open the page. The time of the reading is at the top.
2. Choose a vessel in **Vessel**. Applicability and controls are read only for the chosen vessel.
3. In **Declared vessel profile**, look for missing or unknown fields.
4. After the counts, open the requirements with **Review required** and **No control linked**.
5. Press **Open the compliance passport** to go to the controls and evidence of the vessel.

## What the states mean
- **Not assessed:** there is no valid applicability result for this requirement. The state is unknown.
- **Review required:** the recorded evaluation is not current or the result is not clear.
- **No control linked:** the requirement applies, but at least one of its rules has no linked control.
- **Control linked, not verified:** a control record exists, but there is no current human verification.
- **A person verified the linked controls:** a current human verification is recorded on every linked control. Effectiveness can still be unknown.

## What you cannot do / caution
- The page only reads and changes no record. It gives no compliance verdict and does not replace the decision of an expert or an authority.
- A missing or unknown value does not mean compliant.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **There is no record in this view:** clear the filters. If the list is still empty, no record has been entered yet.

## Related pages
