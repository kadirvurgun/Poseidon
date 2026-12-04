---
key: cyber-control
title: Cyber controls
roles: [DPA, Master, Technical Superintendent, Support / Engineering]
permissions: [cyber.asset.read, cyber.control.read]
related: [cyber-readiness, cyber-incident, evidence-quality, data-trust-center]
screenshots: []
reviewed: false
---
## What this page is for
This page keeps two records of one ship: the list of **IT and OT systems**, and the **cyber controls** with their evidence and their independent review.

## Who uses it
- **Master and Technical Superintendent:** to list the systems and to write the controls.
- **DPA:** to review a control that other people wrote.
- **Support / Engineering:** to read what is recorded.

## Before you start
- To read, you need `cyber.asset.read` and `cyber.control.read`. To write, you need `cyber.asset.write` or `cyber.control.write`, and the ship must be in your editing scope.
- To review, you need `cyber.control.approve`.
- Equipment and evidence can be linked only if you may read them in their own screens.

## Step by step
1. Open the page and choose a ship.
2. In **IT and OT systems**, open **New system**. Write a code and a name, choose the type and the criticality, and link the equipment if it exists. Press **Save**.
3. In **Cyber controls**, open **New control**. Describe the threat, the possible consequence and what you observed. Select the systems concerned and the evidence.
4. Complete the fields under **Missing before submission**, then press **Submit**.
5. A person who wrote no version of the control opens it, writes a reason and chooses **Approve**, **Send back** or **Reject**.
6. If the facts change later, use **Open a new draft**. The approved version stays in the history.

## What the states mean
- **Draft / Sent back:** the control can be edited.
- **In review:** the text is locked until a person decides.
- **Approved:** a person confirmed the content of the record. It does not say that the ship is secure.
- **Unknown:** nobody recorded a value. Unknown never counts as good.

## What you cannot do / caution
- Do not write passwords, keys, network addresses or attack details. The server refuses them.
- If you wrote or edited any version of a control, you can never review it, even if another person edited it last.
- **Implemented** and **None identified** need linked evidence.
- No control can be published as a requirement of the ship, because the product has no approved list of required controls, no recovery objective and no restore test.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **The linked evidence has a newer version:** send the control back, and link the evidence again.
- **The record changed meanwhile:** press **Refresh** and repeat the step.

## Related pages
