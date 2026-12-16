---
key: metric-catalog
title: Metric catalog
roles: [Shore Operations, Technical Superintendent, DPA / HSEQ]
permissions: [directory.read]
related: [executive-dashboard, analytics-reports, data-trust-center]
screenshots: []
reviewed: false
---
## What this page is for
The metric catalog shows the **definition, unit, owner and source** of every indicator in the system. It answers: "What exactly does this number on the dashboard count, and can it be calculated now?"

## Who uses it
- **Shore Operations / Technical Superintendent / DPA / HSEQ:** to read the definition before interpreting a number.

## Before you start
- You need directory read permission (`directory.read`) and the read permission of at least one operational indicator.
- Only the indicators you may read are listed.

## Step by step
1. Open the page and find the indicator in the **Definition** column. An opened row shows the current value, the reasons and, under **Technical details**, the identifier and version.
2. Read the **Unit**, **Owner** and **Source** columns. The source names the place in the analysis document.
3. See the state in the **Can it be calculated?** column.
4. For partial indicators, or indicators that cannot be calculated, open the row and read the reason.
5. Press **Refresh** to check again.

## What the states mean
- **Calculated:** the source of every vessel in your scope was read.
- **Partial data** means that some vessels or records could not be counted; the value is a lower bound.
- **Cannot be calculated:** there is no source, or it could not be read. The value shows as Unknown; it is not zero.
- **Hidden: small group:** small numbers are not shown, to protect persons.
- **Calculated only for a pilot period:** the indicator works with the period on the pilot program page.

## What you cannot do / caution
- You cannot add an indicator or change a definition or formula here.
- The catalog has no target and no threshold; the source documents contain no approved value, so none is invented.
- The values rest on declared records and are not verified.

## If something goes wrong
- **The status could not be read:** the live calculation of that indicator failed. Press **Refresh**; the other rows are valid.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).

## Related pages
