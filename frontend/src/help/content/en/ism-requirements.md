---
key: ism-requirements
title: ISM requirement library
roles: [Regulatory / Assurance, DPA / HSEQ]
permissions: [regulatory.draft.read]
related: [ism-atomic, ism-complete-map, requirements]
screenshots: []
reviewed: false
---
## What this page is for
This page shows only the ISM requirement records. A record is here because its declared instrument names ISM. You review the list by clause, edition and missing information.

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
3. Type a word in **Search** and press **Apply**.
4. Open a row of the list. In the panel beside it open **Show the full trace**. Source, edition, applicability and linked controls are there.
5. To complete a missing field, press the name of the requirement in the panel. It is edited on the requirement draft screen.

## What the states mean
- **Not assessed:** there is no valid applicability result for this requirement. The state is unknown.
- **Control linked, not verified:** a control record exists, but there is no current human verification.
- **Clause not recognised:** the declared instrument does not name a planned clause directly after the code.

## What you cannot do / caution
- For the clause to be recognised, write the instrument with the code name and the clause, for example "ISM Code 7".
- The page only reads and changes no record. It gives no compliance verdict and does not replace the decision of an expert or an authority.
- A missing or unknown value does not mean compliant.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **There is no record in this view:** clear the filters. If the list is still empty, no record has been entered yet.

## Related pages
