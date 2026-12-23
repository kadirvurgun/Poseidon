---
key: regulatory-schema
title: Common regulatory schema
roles: [Regulatory / Assurance, DPA / HSEQ, Tenant Admin]
permissions: [regulatory.draft.read]
related: [requirement-master, regulatory-library, requirements]
screenshots: []
reviewed: false
---
## What this page is for
The common schema shows the 21 fields of the regulatory trace and the record each field is read from. For requirement fields it also shows how many are filled.

## Who uses it
- **Regulatory / Assurance:** to find what is missing in the requirement, source and control records.
- **DPA / HSEQ:** to review the requirement and control trace of a vessel.
- **Tenant Admin:** to see who owns the shared fields and how complete they are.

## Before you start
- You need permission to read requirements and sources (`regulatory.draft.read`) and a read scope for all vessels.

## Step by step
1. Open the page. The time of the reading is at the top.
2. Look at **Owning record**; the value is changed only on that record.
3. For high numbers in **Missing**, open the **Requirement master** page.

## What the states mean
- **Read per requirement:** the value depends on the vessel or control; there is no total here.
- **Not stored in the product yet:** there is no place to record this field; the value is unknown.

## What you cannot do / caution
- Fields cannot be added or changed on this page.
- The page only reads and changes no record. It gives no compliance verdict and does not replace the decision of an expert or an authority.
- A missing or unknown value does not mean compliant.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **There is no record in this view:** clear the filters. If the list is still empty, no record has been entered yet.

## Related pages
