---
key: executive-dashboard
title: Management dashboard
roles: [Shore Operations, Technical Superintendent, Master]
permissions: [directory.read]
related: [analytics-reports, metric-catalog, today, fleet]
screenshots: []
reviewed: false
---
## What this page is for
The management dashboard shows numbers **calculated on the server** from operational records on one screen. It answers: "How many open defects, work orders, low spares, certificate, safety and tug items are there on the vessels I may see, and where are the records?" The page is not a readiness, compliance or performance decision; it has no target and no ranking.

## Who uses it
- **Shore Operations / Technical Superintendent:** to see the open work on their vessels together.
- **Master:** to see the numbers of the own vessel and go to the source list.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one indicator. Indicators you may not read are not listed.
- Only the vessels you are authorised for are counted.

## Step by step
1. Open the page. Each tile shows one indicator, its value and the number of vessels that were read.
2. Press **Show by vessel** on a tile. The chart below shows that indicator vessel by vessel.
3. Press a vessel in the chart or a value in the **All indicators by vessel** table. The source list of that vessel opens.
4. To look at one vessel, choose it in the **Vessel** list. **Open source list** on a tile then goes straight to the records.
5. Press **All vessels** to return to the fleet view, or **Refresh** to read the data again.

## What the states mean
- **A number:** the records of all vessels in scope were read and counted.
- **At least … / Partial data** means that some vessels or records could not be counted. The real number may be higher; the tile shows why.
- **Unknown:** the value could not be calculated. For example, the vessel has no record at all in that module. This is not zero.
- **Not in scope:** the indicator does not apply to this kind of vessel. Tug jobs are counted only for tugs.

## What you cannot do / caution
- The page changes no record; it only reads.
- The numbers rest on declared records. A low number does not prove that a vessel has no problem.
- Vessels are ordered by code; this is not a ranking. There is no indicator per person.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **Unexpected number:** open the source list and review the records with the responsible owner. The definition is on the [Metric catalog](/app/metric-catalog) page.

## Related pages
