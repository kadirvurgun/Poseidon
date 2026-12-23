---
key: safety-digital-twin
title: Recorded safety state
roles: [Master, DPA / HSEQ, Technical Superintendent]
permissions: [hse.safety_event.read, hse.risk.read, departure.readiness.read]
related: [vessel-dashboard, command-bridge, safety-events, departure-signoff]
screenshots: []
reviewed: false
---
## What this page is for
It shows the recorded state of one ship or tug on one page: decisions, voyage, risk, safety events, equipment and evidence.

**It is not a simulation.** It produces no risk prediction, no score and no ready decision.

## Who uses it
- **Master, DPA / HSEQ, Technical Superintendent:** to see the open matters of a vessel together with the missing sources.

## Before you start
- You must choose a vessel.
- Each list needs its own read permission. A list you may not read is left out of the page.

## Step by step
1. Choose the vessel.
2. Read the vessel details and the latest recorded decisions.
3. Check the open safety events, actions and risks.
4. Note the headings whose source is not configured.
5. Open a row to see the record on its own page.

## What the states mean
- **The source is not configured:** the product does not receive this information. The state is unknown, not zero.
- **No record yet:** the module holds no record for this vessel. It does not mean that there is no problem.

## What you cannot do / caution
- The current position, shore support and DPA receipts are not held in this product.
- Confidential safety reports are never shown or counted here.
- The page does not decide about departure, work or fitness for service.

## If something goes wrong
- **The data could not be read:** check your connection and press **Retry**.
- **The page does not open:** ask your tenant administrator about your permission (13.03 §10).

## Related pages
