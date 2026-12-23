---
key: applicability
title: Applicability
roles: [Regulatory / Assurance, DPA / HSEQ, Master]
permissions: [regulatory.draft.read]
related: [compliance-workspace, regulatory-trace, requirements]
screenshots: []
reviewed: false
---
## What this page is for
This page shows the result of the recorded applicability evaluation for each requirement. It also names the vessel facts the rule could not read.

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
3. Read whether the evaluation is current. If it is not, the reasons are listed.
4. Open a requirement in the list, then **Show the full trace** in the panel and look at **Vessel facts the rule could not read**.
5. For a new evaluation, press **Open the compliance passport**.

## What the states mean
- **Applicable:** at least one rule gave the result applicable in the current evaluation.
- **Not applicable:** all rules gave the result not applicable in the current evaluation. Missing information never gives this result.
- **Review required:** the recorded evaluation is not current or the result is not clear.
- **Not assessed:** there is no valid applicability result for this requirement. The state is unknown.

## What you cannot do / caution
- The page runs no evaluation and changes no result.
- The page only reads and changes no record. It gives no compliance verdict and does not replace the decision of an expert or an authority.
- A missing or unknown value does not mean compliant.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **There is no record in this view:** clear the filters. If the list is still empty, no record has been entered yet.

## Related pages
