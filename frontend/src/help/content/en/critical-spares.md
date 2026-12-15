---
key: critical-spares
title: Critical spares and requisitions
roles: [Chief Engineer, Technical Superintendent]
permissions: [spare.read, spare.write, requisition.propose, requisition.approve]
related: [pms-command-center, work-order-center, defects]
screenshots: []
reviewed: false
---
## What this page is for
The critical spares and requisitions page shows the selected vessel's **declared stock, minimum and maximum, low-stock alerts and technical requisition proposals**. It answers: "Which critical spare reached its minimum, how many open work orders reference it, and has a technical requisition been proposed and decided?" Counts are human declarations and are not verified against a store.

## Who uses it
- **Chief Engineer / Technical Superintendent:** to follow critical spare minimum thresholds and start a technical requisition (13.03 §5). The person who proposes a requisition and the person who approves it are different people.

## Before you start
- Viewing needs `spare.read`. Defining spares and recording counts needs `spare.write`, proposing a requisition `requisition.propose` and deciding `requisition.approve`.
- Proposals and decisions require a signed-in human user.
- Choose the right vessel from the **Vessel** list.

## Step by step
1. The page opens on the spares of every vessel in your scope; double-click a row or choose a vessel to open its **Critical spares** view. Read the **Low stock** and **Review required** counts at the top.
2. On each table row, read **Spare criticality**, **Equipment criticality**, **Stock state**, **Projected**, **Min / max** and **Open work orders**.
3. Press **New critical spare** for a new spare or **Edit** for an existing one. Enter **Part number**, **Name**, **Unit**, **Minimum stock**, **Maximum stock** and **Reorder point**. Leave thresholds empty when not decided. Choose the equipment, the preferred supplier and the responsible role by name.
4. To enter a count, tick **Record a new stock count**, fill in **Counted quantity** and, if they are written on the part, batch and expiry. Press **Save**. The server keeps the quantity it expected at that moment.
   If the last count holds a typing error, tick **Correct this count** instead. The time of the count and the quantity expected then do not change.
5. On a **Low stock** row with no open requisition, press **Propose requisition**. The server computes the proposed quantity (maximum minus projected stock). If no maximum is set, no quantity is proposed and the approver must enter **Approved quantity**.
6. In the **Technical requisitions** view, an authorised person who did not make the proposal checks **Approved quantity** and presses **Approve for ERP export**, or chooses a **Rejection reason** and presses **Reject**.
7. Open **ERP export reference** on an approved requisition to see the reference.

## What the states mean
- **Low stock:** projected stock (last declared count minus spares recorded on work orders submitted since that count) is at or below the minimum. The requisition proposal is offered on this row, but not for a spare that is out of use.
- **Above minimum (declared):** projected stock is above the minimum; the count is not verified.
- **Minimum not configured:** no threshold was entered. An empty threshold is reported as review required, never as healthy.
- **Stock unknown / Consumption unresolved:** stock could not be calculated. Unknown does not mean "enough stock".
- **Proposed / Approved for ERP export / Rejected:** the state of the technical requisition.
- **Critical (declared) / Non-critical (declared) / Unknown:** spare criticality is a declaration.

## What you cannot do / caution
- You cannot decide a requisition you proposed. The page says "You proposed this; another person must decide."
- Proposal and approval are separate human acts. Approval only creates an ERP export reference; no purchase order, vendor or price is managed here.
- The reorder point lies between minimum and maximum and is information for the person who orders. Low stock is assessed against the minimum stock.
- The preferred supplier comes from the approved supplier list of the company. Without an approved list nothing can be chosen.
- Retired equipment is not offered. The expected quantity and the variance of a count use only the consumption up to the time of that count.
- While offline, data cannot be refreshed and no action can be taken.

## If something goes wrong
- **The linked record is not available to you:** the message starts with the name of the field. Choose that link again; the rest of your draft is kept.
- **The record changed:** use **Retry** to refresh the page and try again.
- **Outcome unknown:** **Retry same command** sends the same command.
- **The request was rejected by a rule:** check the stock state and open requisition information.
- **You do not have permission:** check your role and vessel context; contact your tenant administrator if needed (13.03 §10).

## Related pages
