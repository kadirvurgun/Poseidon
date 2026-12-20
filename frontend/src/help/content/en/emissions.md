---
key: emissions
title: Energy and emissions
roles: [Master, Chief Engineer, Shore Operations, Regulatory / Assurance]
permissions: [operations.record.read, operations.record.write, operations.record.verify]
related: [emission-factors, emission-applicability, environmental-ops]
screenshots: []
reviewed: false
---
## What this page is for
The page keeps the fuel reports of every vessel. With a vessel chosen it shows the year figures that the company calculates from them: CII (MARPOL Annex VI Regulation 28), EEOI (MEPC.1/Circ.684), the EU ETS emissions and allowances to surrender, and the FuelEU Maritime GHG intensity and balance. A third view shows the sludge and waste balance from the record books.

## Who uses it
- **Master / Chief Engineer:** write and submit the fuel report of a voyage or a period.
- **Shore Operations:** verify a submitted report against the record books and the bunker delivery notes, or return it with a reason.
- **Regulatory / Assurance:** read the year figures and the reasons why a figure is unknown.

## Before you start
- The figures use only the factor sets that a second person approved under **Emission factors**. Without an approved set every figure that needs it is shown as unknown.
- A tug, and a ship below 5,000 GT, is not rated for CII. The page says so with the reason instead of a rating.

## Step by step
1. Choose **New** and the vessel. Enter the start and the end (UTC), the EU scope, the ports, the distance, the cargo and the fuel used.
2. A value that is not known is entered as unknown with the reason. It is never taken as zero.
3. Save the draft. The record shows what is still needed before submission.
4. **Submit.** A report ends in the year it starts, and its time does not overlap another sent report of the vessel.
5. Another person verifies the report, or returns it with a reason. A verified report can be reopened with a reason.
6. Choose the vessel in the list and open **Year figures** to see the figures of a year, and **Sludge and waste** for the balance of a period.

## What the states mean
- **Unknown:** a value, a report for part of the year, or an approved factor set is missing. The reasons are listed next to the figure.
- **Not applicable:** the regulation does not cover this vessel; the reason is shown.
- **Provisional:** the year is not over (figures up to today), or a counted report is submitted but not verified yet. A provisional figure is never rated.
- **Final:** a finished year with no gap whose reports are all verified. Only then is a CII rating shown.
- A finished year with a gap at its start, between two reports or at its end shows CII, EU ETS and FuelEU as unknown with the reason "part of the year has no report".

## What you cannot do / caution
- These figures are the company's own calculation. They are not a verified emissions report, not a DCS or MRV submission and not a rating by an administration.
- CII correction factors, FuelEU pooling and banking, and EU ETS derogations are not applied.
- The person who wrote or submitted a report cannot verify it, also not with another account. HR must link every account to a person; a decider or a writer without a linked account is refused.
- From 2026 the EU ETS figure of a vessel that burns LNG needs an approved methane slip factor; without one it is unknown.

## If something goes wrong
- **Another sent report covers this time:** change the period, or have that report returned and corrected.
- **The report is not complete:** complete the list "Missing".
- **The record changed meanwhile:** refresh and repeat the step.
- **Link this account to a person in HR first / a writer has no linked account:** ask HR to link the account to its person, then repeat.
- **Tanks without a sounding:** the waste view names the tank and whether the sounding at the start or at the end of the period is missing.

## Related pages
