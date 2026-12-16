---
key: regulatory-control
title: Regulatory control center
roles: [Regulatory / Assurance, DPA / HSEQ]
permissions: [regulatory.draft.read]
related: [compliance-workspace, regulatory-coverage-matrix, regulatory-trace]
screenshots: []
reviewed: false
---
## What this page is for
The regulatory control center shows requirements with their controls. Planned clauses, recorded requirements and the control state of the chosen vessel are side by side.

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
4. In **Controls of applicable requirements**, look at the count of **No control linked**.
5. Open a requirement in the list, then **Show the full trace** in the panel. Source, edition, applicability and linked controls are there.

## What the states mean
- **No requirement recorded:** the topic is in the plan but not recorded in the product. It does not count as covered.
- **Control linked, not verified:** a control record exists, but there is no current human verification.
- **A person verified the linked controls:** a current human verification is recorded on every linked control. Effectiveness can still be unknown.
- **Review required:** the recorded evaluation is not current or the result is not clear.

## What you cannot do / caution
- The planned topics come from the work plan of the project. They are unverified candidates, not legal text and not a complete list.
- The page only reads and changes no record. It gives no compliance verdict and does not replace the decision of an expert or an authority.
- A missing or unknown value does not mean compliant.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **There is no record in this view:** clear the filters. If the list is still empty, no record has been entered yet.

## Related pages
