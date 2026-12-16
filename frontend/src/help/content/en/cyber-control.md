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
The page opens with the cyber controls of every vessel that you can see. When you choose a vessel, it shows three records of that vessel: the list of **IT and OT systems**, the **cyber controls** with their evidence and independent review, and the **restore tests**.

## Who uses it
- **Master and Technical Superintendent:** to list the systems and to write the controls.
- **DPA:** to review a control that other people wrote.
- **Support / Engineering:** to read what is recorded.

## Before you start
- To read, you need `cyber.asset.read` and `cyber.control.read`. To write, you need `cyber.asset.write` or `cyber.control.write`, and the ship must be in your editing scope.
- To review, you need `cyber.control.approve`.
- Equipment and evidence can be linked only if you may read them in their own screens.

## Step by step
1. Open the page. Open a row of the list, or choose a vessel in **Vessel** in the toolbar of the list. **New** first asks which vessel the record is for.
2. In **IT and OT systems**, press **New system**. Each list also has a row menu with the steps that are open for that record. Write a code and a name, choose the type and the criticality, and link the equipment if it exists. Press **Save**.
3. In **Cyber controls**, open **New control**. Describe the threat, the possible consequence and what you observed. Select the systems concerned and the evidence.
4. Complete the fields under **Missing before submission**, then press **Submit**.
5. A person who wrote no version of the control opens it, writes a reason and chooses **Approve**, **Send back** or **Reject**.
6. If the facts change later, use **Open a new draft**. The approved version stays in the history.
7. After a restore test, open **New restore test**. Choose the system and enter the times, the integrity check and the scope. If it is not known up to when the data is complete, leave that time empty and write why.
8. Another person with `cyber.control.approve` opens the test, checks it and verifies it or sends it back. A test that was sent back is recorded again as a new test.

## What the states mean
- **Draft / Sent back:** the control can be edited.
- **In review:** the text is locked until a person decides.
- **Approved:** a person confirmed the content of the record. It does not say that the ship is secure.
- **Result against the targets:** **Met** only if another person verified the test, it is complete and correct, it is not too old, and the recovery time and the loss of data are inside the targets of the company list.
- **Unknown:** nobody recorded a value. Unknown never counts as good.

## What you cannot do / caution
- Do not write passwords, keys, network addresses or attack details. The server refuses them.
- If you wrote or edited any version of a control, you can never review it, even if another person edited it last.
- **Implemented** and **None identified** need linked evidence.
- The list of required controls, the recovery targets and the age limit are a company rule. Without an approved list no test result can be met.
- An access review is a control too. Use the code that the list has for it.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **The linked evidence has a newer version:** send the control back, and link the evidence again.
- **The record changed meanwhile:** press **Refresh** and repeat the step.

## Related pages
