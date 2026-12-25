---
key: vdr
title: Voyage data recorder (VDR)
roles: [Master, DPA, Chief Engineer, Technical Superintendent]
permissions: [vdr.profile.read, vdr.profile.edit, vdr.applicability.assess, vdr.task.open, vdr.task.report, vdr.task.verify, vdr.package.import, vdr.timeline.read, vdr.finding.draft, vdr.dashboard.read, vdr.exception.review, vdr.settings.draft, vdr.settings.approve]
related: [safety-events, confidential-reporting, action-plan]
screenshots: []
reviewed: false
---
## What this page is for
You keep the device profile and the annual performance test of the bridge voyage data recorder (VDR or S-VDR). After an event you follow the preservation of the recording as a task, record the integrity of recording packages, build the event timeline and carry out the review. Automatic intake (phase 2) and the AI summary (phase 3) are company settings; they stay off until one person proposes and another person approves them.

## Who uses it
- **Master / officer of the watch:** opens the preservation task and reports that the recording was preserved, with method and evidence.
- **Independent verifier:** verifies or returns the report. This right is given to a person separately.
- **DPA / safety team:** follows the dashboard, reviews the exception of recordings not preserved, registers packages, prepares the timeline and the review.
- **Chief engineer / technical superintendent:** updates the device profile and the tests.

## Before you start
- Every action needs its own right. The list shows only events you may see; confidential reports are visible only to the authorised team.
- POSEIDON never sends commands to the recorder and never receives the raw package. The package stays on board; only its SHA-256 digest, size and on-board location are kept here. Audio never leaves the vessel.

## Step by step
1. Open a vessel on the **Fleet devices** tab. Declare the device status (VDR, S-VDR, no device, unknown) and the channels. For "no device" or "unknown" enter the reason and the source date.
2. Applicability is recorded by an authorised person who did not describe the device. An exemption needs a document reference.
3. Plan the annual test and record its result. Certificate number and evidence are entered together.
4. Open the event on the **Event files** tab. On **Preservation task** open the task and report the preservation with a time that names its zone, the method and the evidence.
5. On **Recording packages** record the digest, size, content class, scan result and on-board location. If the scan or the class is not known yet, enter it once later with **Record check result**.
6. On **Timeline** choose the range. To add a tug log entry, link the tug job to the event first.
7. On **Review** write the observations, limitations and gaps and submit. Another person verifies it.

## What the states mean
- **In assessment / Awaiting confirmation / Confirmation reported / Confirmation verified:** the steps of the preservation task.
- **Not preserved:** the recording was not preserved; it stays so after the DPA review and never counts as success.
- **Device unknown:** no device has been declared; the test is not treated as "not applicable".
- **Quarantined:** the digest did not match or the scan failed; the package cannot be used.
- **No certificate / Declared:** POSEIDON never marks a certificate valid.

## What you cannot do / caution
- You cannot verify or return your own report, and you cannot verify your own review.
- Audio and image channels (radar, ECDIS) are never copied.
- No value is invented: zero is zero, missing stays empty. A time without a zone is not placed on the UTC line.
- A job summary has no time.
- On the **Company setting** tab one person proposes a change with a reason (`vdr.settings.draft`) and another person approves or rejects it (`vdr.settings.approve`). The proposer cannot approve their own proposal. Automatic intake needs a share consent reference.
- **Automatic intake** is read-only: nothing is written to the recorder. The onboard export (POSEIDON derived CSV) is sent from the **Automatic intake** tab of the event. The system computes the SHA-256 again, scans the file for viruses and takes the same package for the same device only once. A differing digest or a failed scan quarantines the intake. Audio and reference channels are never taken.
- Every intake stays **"automatically received, not reviewed"** and is marked so on the timeline. A person other than the uploader accepts it for review or rejects it with a reason, from the **Automatic intake** queue or the event page. Acceptance is not verification; a rejected intake leaves the timeline. A review can cite only intakes accepted for review.
- The **AI summary** uses only the derived timeline and entries, cites its rows and changes no state; it is stored nowhere. The screen always says "AI draft — not a safety or accident assessment, human review required". A draft cut at the length limit is shown as **INCOMPLETE**. The company assistant consent switch must be on as well.
- Audio, crew names, master and witness statements are never sent to the model. Other observation text is sent only with a separate switch, with names, phone numbers and e-mail addresses removed. Request and response content is not written to logs.
- These phases were opened with user approval (23.12.2026); expert verification is pending.

## If something goes wrong
- **Separation of duties:** another authorised person must do this step.
- **There is already an open preservation task for this event:** finish the current task.
- **This digest is registered for another device / digest mismatch:** check the package source on board.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
