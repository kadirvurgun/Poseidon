---
key: port-activity-sof
title: Port activity and SOF
roles: [Master, Chief Engineer]
permissions: [operations.port.read, operations.port.write, operations.port.finalize]
related: [noon-report, deck-daily-log, fuel-bunker-log, today]
screenshots: []
reviewed: false
---
## What this page is for
The port activity and SOF page keeps the selected ship's **port events** as an operational record with evidence references, and lets an appointed person finalize the **Statement of Facts (SOF)** internally. It answers: "Which port events did we declare, in which UTC order and interval, with which cargo, draught, pilot, tug, delay and protest references, and has an appointed person finalized this SOF revision?" The page produces no signature, laytime or demurrage, and recorded events are not instructions or approved planned windows.

## Who uses it
- **Master:** to keep arrival and port activity as an operational record with evidence and to finalize the SOF (13.03 §2).
- **Chief Officer / Chief Engineer:** to record port events and, with a current appointment, to finalize the SOF.

## Before you start
- **Fields that link to another record** (voyage, port, port call, letter of protest, evidence) are chosen from a list by name. You need the read permission of that module; without it the form says so and the field can stay Unknown.
- The port comes from the **Port list** of the company (**Parameters and system definitions**, tab **Company rules**). A second person approves it.
- The port call is entered in the **Voyage center**. Choose the voyage and the port first; only their calls are offered.
- Without a ship the page opens on the records of **every ship you can see**, with a **Vessel** column and filter; opening a row goes to that ship's record. **New** asks which ship the record is for (only ships you may write on). The list shows declared values as entered, never as verified.
- Reading needs `operations.port.read`; saving drafts needs `operations.port.write` and edit rights on this ship.
- Finalizing needs `operations.port.write`, edit rights on this ship and `operations.port.finalize`, plus a current finalization appointment (Master, Chief Officer or Chief Engineer) for this ship.

## Step by step
1. Pick a row in the all-ships list, or filter by **Vessel**. **Recorded port event timeline** lists the returned events in the server's UTC order. Search and the column filters narrow the list.
2. Read **Statement of Facts timeline** below the list when one ship is chosen: each event with **Recorded interval**, **Delay reason** and **Remarks**.
3. Press **New**. To change a recorded draft, open it and press **Edit**. Fill in **Port call context**, **Recorded activity and timing**, **Cargo and draught declarations** and **Support, exceptions and evidence**. Event times need Z or an explicit UTC offset. **Cancel record** (with a reason) is offered only while no Statement of Facts is finalized for the record; the record stays visible as cancelled. A record that another record in use names cannot be cancelled; take the link out there first.
4. Press **Save unverified draft**. Each save adds a revision to **Recorded revision history**.
5. On a saved record, open **Statement of Facts finalization**. If **Required facts missing** is shown, complete those fields first.
6. Choose your **Appointment** and press **Finalize SOF**. The system records who finalized, when, the duty and the reason.

## What the states mean
- **DRAFT:** the SOF is not finalized.
- **FINAL (internal):** an appointed person finalized this revision. It is internal: not a signature and not an external agreement.
- **Signature not recorded:** always shown; no signature exists on this page.
- **Amended after FINAL: a new review and finalization are required.:** the record was saved again after finalization and is back to DRAFT.
- **Required facts missing:** voyage, port, port call, activity type or start time is missing or Unknown. Unknown is not enough for a final SOF.
- **Review required / Unverified draft record:** port events are declarations; nothing is verified.
- **Draft (not finalized) / Final (internal; not a signature):** the SOF state the server recorded for this revision, shown in the record summary. Final comes only from a recorded human finalization.

## What you cannot do / caution
- The system never finalizes the SOF. Finalization is a human act by an appointed Master, Chief Officer or Chief Engineer (13.03 §2).
- Finalize SOF stays disabled while required facts are missing or no appointment exists.
- A withdrawn port call or a cancelled voyage cannot be made final. A newer revision of the voyage is no obstacle. Another voyage or port clears the chosen port call.
- Finalization is not a signature, not an external agreement and not laytime or demurrage.
- The page footer states: "SOF finalization is an internal human act recorded in the finalization panel by an appointed Master, Chief Officer or Chief Engineer. Signatures, operational/legal approval and offline capture remain unavailable."
- Saving drafts and finalizing need a current online session; this page has no offline capture.

## If something goes wrong
- **The linked record is not available to you:** the message starts with the name of the field. Choose that link again; the rest of your draft is kept.
- **"No current finalization appointment for this vessel.":** check your role and ship context with your tenant administrator (13.03 §10).
- **"Outcome unknown: retry sends the same command once.":** use **Retry**; do not start a new finalization.
- **"Command not accepted":** read the code shown, reload the record with **Read current saved record** and try again.
- **"The saved source changed.":** explicitly reload or discard before saving again.

## Related pages
