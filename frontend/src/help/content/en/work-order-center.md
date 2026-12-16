---
key: work-order-center
title: Work orders
roles: [Chief Engineer, Technical Superintendent, Crew / OOW / Engineer]
permissions: [workorder.read, equipment.read, maintenance.read, workorder.write, workorder.release, workorder.execute, workorder.verify, workorder.close]
related: [pms-command-center, defects, critical-spares, service-engineer-report, operational-downtime, offline-conflict-center]
screenshots: [1]
reviewed: false
---
## What this page is for
The work order center holds the **draft work orders and declared execution records** of the selected vessel. It answers: "Which work orders exist on this vessel, and which have been released, executed, had evidence submitted and been verified by a person?" Every saved revision is kept in immutable history. Verification and closure are not return to service, permit or risk approval.

## Who uses it
- **Chief Engineer / Technical Superintendent:** to open, release, verify and close planned and unplanned work orders (13.03 §5).
- **Engineer / crew:** to start assigned work and record and submit readings, spares, photo and document evidence (13.03 §6).

## Before you start
- Reading needs `workorder.read`, `equipment.read` and `maintenance.read`. Drafts need `workorder.write`, release `workorder.release`, execution `workorder.execute`, verification `workorder.verify` and closure `workorder.close`.
- Release, verification and closure require a signed-in human user.
- Choose the right vessel from **Select a vessel or tug**.

## Step by step
1. The page lists the records of every vessel you can see; for one vessel use the **Vessel** field above the list. A row, or **View**, opens the record to read.
2. For new work, press **New** and choose the vessel if asked, fill in the fields and press **Save unassessed draft**. Incomplete drafts can be saved. Choose **Equipment reference**, **Job reference**, **Assigned person**, **Photo evidence reference** and **Document evidence reference** by name. Work order type, priority (P1 to P4) and criticality come from the list of the source. The list of persons holds the crew members assigned to the vessel today. **Cancel record** (with a reason) is offered only for a draft that was never released and holds no work or evidence; the record stays visible as cancelled. A record that another record in use names cannot be cancelled; take the link out there first.
3. In **Execution and evidence**, if you have release permission, choose **Declare required evidence** under **Required evidence policy**, tick the evidence kinds and press **Release work order**. If you release without declaring, verification stays blocked until a releaser uses **Change required evidence** → **Save required evidence**.
4. The executor presses **Start work**, fills in **Readings**, **Spares consumed**, **Photo and document evidence**, **Work done** and **Findings**, presses **Save evidence** and then **Submit evidence**.
5. An authorised verifier who did not execute the work reviews the evidence. They press **Record verification**, or choose a **Return reason** and press **Return to executor**.
6. For a verified work order, an authorised person presses **Record closure**.
7. See earlier revisions in **Immutable work order history**. If a downtime record is needed, use **Open linked downtime draft**.

## What the states mean
- **Not released for execution. / Released / In progress:** the work is not yet released, is released, or is being executed.
- **Evidence submitted:** the executor declared the work and the evidence. It does not mean verified.
- **Verified (human record):** recorded by an authorised verifier who did not execute the work. **Closed (human record)** is a separate step.
- **Required evidence missing / Present, pending human verification / Verified by a human:** the state of the required-evidence gate.
- **Review required: policy not configured:** no required evidence was declared. Not configured never means nothing is required; verification stays blocked.
- **Returned by verifier:** the work went back to the executor with the reason shown.

## What you cannot do / caution
- If you executed the work, you cannot verify or close it. The page says "You executed this work, so you cannot verify or close it."
- If the work order has a maintenance plan, its equipment must be the equipment of the plan. If the plan names a job, the job must be the same. Anything else is refused.
- Who did and who verified the work is filled in from the execution record and shown by role. The product holds no permits to work: the permit stays **Unknown**. No linked risk assessment does not mean that none is needed.
- Naming a person gives that person no right. The person still needs the execution permission.
- Evidence submitted, Verified and Closed are separate human records. The page never declares equipment ready for service.
- The "Saved work order source" summary describes the saved draft fields and states: "Release, evidence recording, independent verification and closure are recorded in the execution panel. Submitted evidence is accepted only by independent human verification, never by the person who did the work; there is no separate evidence-acceptance step, and verification is not a return-to-service decision." These actions are taken in **Execution and evidence**.
- Readings are kept as declared; no unit conversion or threshold is applied.
- The offline evidence queue works only when an approved offline policy exists and while work is in progress. Conflicts are never merged automatically; use **Open conflict center** and a person decides.

## If something goes wrong
- **The linked record is not available to you:** the message starts with the name of the field. Choose that link again; the rest of your draft is kept.
- **The record changed or this action is not allowed in its current state:** use **Reload** to read the current record and try again.
- **Outcome unknown:** **Retry same command** sends the same command; it does not create a new record.
- **Permission or human authority is missing:** check your role and vessel context; contact your tenant administrator if needed (13.03 §10).
- **The required-evidence gate rejected this action:** complete the missing evidence kinds. If a record cannot be verified, check the evidence and its provenance with the verifier (13.03 §10).

## Related pages
