---
key: regulatory-library
title: Compliance center
roles: [Regulatory / Assurance, DPA / HSEQ]
permissions: [regulatory.draft.read]
related: [requirements, requirement-master, regulatory-coverage-matrix]
screenshots: []
reviewed: false
---
## What this page is for
The compliance center puts all recorded requirements in one list. Each row shows the instrument, edition, source, qualification and missing information.

## Who uses it
- **Regulatory / Assurance:** to find what is missing in the requirement, source and control records.
- **DPA / HSEQ:** to review the requirement and control trace of a vessel.
- **Auditor:** to follow the path from a requirement to its evidence in an audit.

## Before you start
- You need permission to read requirements and sources (`regulatory.draft.read`) and a read scope for all vessels.
- For the applicability and controls of a vessel you also need the read permissions for controls, evidence, files and applicability.

## Step by step
1. Open the page. The time of the reading is at the top.
2. Narrow the list to one code with **Instrument group**, or type a word in **Search** and press **Apply**.
3. Choose a vessel in **Vessel**. Applicability and controls are read only for the chosen vessel.
4. Open a requirement in the list, then **Show the full trace** in the panel. Source, edition, applicability and linked controls are there.
5. To complete a missing field, press the name of the requirement. It is edited on the requirement draft screen.

## What the states mean
- **Draft:** the record is not qualified; it waits for an expert review.
- **Missing information:** lists the fields the requirement does not declare.
- **Not assessed:** there is no valid applicability result for this requirement. The state is unknown.
- **Control linked, not verified:** a control record exists, but there is no current human verification.

## What you cannot do / caution
- The page only reads and changes no record. It gives no compliance verdict and does not replace the decision of an expert or an authority.
- A missing or unknown value does not mean compliant.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **There is no record in this view:** clear the filters. If the list is still empty, no record has been entered yet.

## Related pages
