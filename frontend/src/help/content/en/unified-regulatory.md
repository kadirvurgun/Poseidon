---
key: unified-regulatory
title: Unified regulatory control center
roles: [Regulatory / Assurance, DPA / HSEQ, Master]
permissions: [regulatory.draft.read]
related: [regulatory-control, applicability, regulatory-coverage-matrix]
screenshots: []
reviewed: false
---
## What this page is for
The unified center puts ISM, SOLAS, STCW, MLC, MARPOL and other instruments together for one vessel. No fleet ratio is calculated.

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
3. Note the missing fields in the vessel profile.
4. Narrow the list to one code with **Instrument group**, or type a word in **Search** and press **Apply**.
5. Open a requirement in the list, then **Show the full trace** in the panel. Source, edition, applicability and linked controls are there.

## What the states mean
- **No requirement recorded:** the topic is in the plan but not recorded in the product. It does not count as covered.
- **Not assessed:** there is no valid applicability result for this requirement. The state is unknown.
- **Review required:** the recorded evaluation is not current or the result is not clear.
- **Instrument not declared:** the instrument field of the requirement is empty; the record cannot enter a code library.

## What you cannot do / caution
- The planned topics come from the work plan of the project. They are unverified candidates, not legal text and not a complete list.
- The page only reads and changes no record. It gives no compliance verdict and does not replace the decision of an expert or an authority.
- A missing or unknown value does not mean compliant.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **There is no record in this view:** clear the filters. If the list is still empty, no record has been entered yet.

## Related pages
