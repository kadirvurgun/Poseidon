---
key: gas-tanker-workspace
title: Gas tankers
roles: [Shore Operations, Master, Technical Superintendent]
permissions: [directory.read]
related: [vessel-type-hub, tanker-workspace, special-ship-profile, certificate-command-center]
screenshots: []
reviewed: false
---
## What this page is for
This page shows the ships whose recorded type reads as **gas tanker**, and only for those ships the departure decisions, noon reports, port events, certificates and audit findings.

## Who uses it
- **Shore Operations / Technical Superintendent:** to look at the ships of this type together.
- **Master:** to see the records of the own ship in the type view.

## Before you start
- You need directory read permission (`directory.read`).
- The page covers ships only; tugs are not listed.
- The operational lists also need the read permission of their module.

## Step by step
1. Open the page. To look at one vessel, choose it in the **Vessel** field.
2. Check the list of ships in the first section.
3. Look for a missing ship in **Recorded types that match no workspace** and **Vessels without a readable ship type**.
4. Press the name of a record to open the screen that owns it, and do the work there.
5. Come back to the page and press **Refresh**.

## What the states mean
- **At least:** some ships have no recorded type; the real number can be higher.
- **This module has no record yet:** the state is unknown, not zero.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.

## What you cannot do / caution
- A ship is matched only by the words of its recorded type, for example "gas carrier", "LNG carrier" or "LPG tanker". Its name, cargo or size is not used.
- **Cargo containment and condition** has no approved source; the page shows no cargo suitability or safety result.
- The page only reads. It changes no record and gives no authority.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
