---
key: emission-applicability
title: Emission regulation applicability
roles: [Regulatory / Assurance, Shore Operations]
permissions: [regulatory.draft.read, applicability.read]
related: [applicability, regulatory-change-register, vessel-registry]
screenshots: []
reviewed: false
---
## What this page is for
See which emission regimes may apply to each of your ships and tugs: FuelEU Maritime, EU ETS, EU MRV, IMO DCS and IMO CII. Not every regulation applies to every vessel: the result follows the vessel kind, the ship type, the gross tonnage and the voyage (a call at an EU port). The page only shows applicability; it calculates no emission quantity, cost or allowance.

## Who uses it
- **Regulatory assurance / compliance office:** reviews which regimes may apply and which inputs are missing.
- **Shore operations and technical superintendents:** check the vessels they are responsible for.

## Before you start
- You need the regulatory reading right and the applicability reading right.
- Record the ship type and the gross tonnage of the vessel (regulatory profile, or the vessel registry for the tonnage). Missing values stay Unknown.
- The regimes are candidate rules. Their thresholds are not yet checked against the primary IMO or EU text.

## Step by step
1. The list shows one row per vessel and regime. Filter by vessel, type (ship or tug), regime, outcome, rule status or review.
2. Read the **Outcome** column: Applies, Does not apply or Unknown.
3. Read the **Rule status** column: Candidate (information) or In force.
4. Open a row to see the vessel's inputs with their knowledge state and source, and the criteria and reason tree of every regime.
5. Complete the missing inputs on the vessel's own pages; the page shows the new result on the next read.

## What the states mean
- **Applies:** with the recorded inputs the regime's criteria are met.
- **Does not apply:** a verified input clearly fails at least one criterion (for example a verified tonnage below the threshold). When only a declared, unverified value would rule the regime out, the result stays Unknown and needs review.
- **Unknown:** an input is missing, conflicting or cannot be mapped; a person must review. Unknown is never shown as Does not apply.
- **Candidate (information):** a draft rule with an unverified source. It never creates a mandatory control.
- **In force:** your own rule for this regime was carried to In force in the regulatory lifecycle by a second person with a primary source. Only then can an applying regime be a mandatory control.
- **Review required:** the result rests on declared, unverified or unknown inputs, or on a candidate rule. An in-force rule never becomes a mandatory control on a declared, unverified input.
- **Source conflict:** two of your rules for the same regime are both in force. Neither is applied; the regime is shown as a candidate until one is withdrawn.

## What you cannot do / caution
- This page cannot change any rule or vessel record; it only reads.
- A candidate regime is information, not a legal decision. A qualified person confirms the thresholds and exemptions against the primary text.
- The voyage input (call at an EU port) has no source yet, so the EU regimes of a large ship stay Unknown until it does.
- No emission, cost or allowance figure is calculated here.

## If something goes wrong
- **You are not allowed to read emission applicability:** ask your administrator for the regulatory and applicability reading rights.
- **Vessel not found or not in your scope:** the vessel is outside the vessels you may see.
- **You are offline:** the page shows the last rows read; reconnect and retry.
- **Many rows are Unknown:** record the ship type and the gross tonnage of the vessels.

## Related pages
