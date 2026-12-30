---
key: remote-operations
title: Remote operations
roles: [DPA, Shore Operations, Master]
permissions: [remoteops.read, remoteops.write, remoteops.configure]
related: [vdr, ais-map, safety-events]
screenshots: []
reviewed: false
---
## What this page is for
It keeps the **remote operation profile**, the **operation event log** and the **intervention queue** of a remotely operated or semi-autonomous vessel. POSEIDON records and queues; it does not control the ship and sends no command to the vessel or the remote operation centre.

## Who uses it
- **The designated person ashore (DPA) and the office operations team:** draft and approve the profile and watch the queue.
- **Remote operation centre staff and the master:** record operator notes and declared mode or control changes, and claim and resolve interventions.

## Before you start
- Without an approved profile the feature is off; the page shows "Not configured".
- A person with `remoteops.configure` drafts the profile; **another** person approves it.
- Events and interventions need `remoteops.write`.

## Step by step
1. Choose the vessel.
2. With **New profile draft**, enter the operation class, the centre details, the events that open an intervention automatically (link lost, alarm raised), the alarm classes and the response time; save the draft.
3. Another authorised person opens the draft and chooses **Approve draft**.
4. In the event log, use **Record event** for an operator note or a declared mode or control change.
5. To switch the feature off, draft a switch-off with **Switch off (retire profile)**; when another authorised person chooses **Approve switch-off**, the page shows Not configured.
6. In the intervention queue, open a row and choose **Claim**; then **Resolve** with a reason and the action taken, or **Hand over** with a reason and the recipient.

## What the states mean
- **Not configured:** no approved profile; no event or intervention can be recorded.
- **Awaiting approval:** a draft waits for a second person; the feature is still off.
- **Profile approved:** recording is on. The class and centre details are the customer's declaration and are not verified.
- **Open / Claimed / Resolved / Handed over:** the state of an intervention. **Overdue** marks a live intervention past its response time.

## What you cannot do / caution
- You cannot approve a draft you prepared.
- A restored link or an alarm cleared by the source does not close an intervention; it only adds a note.
- Only the person who claimed an intervention resolves or hands it over. AI and impersonated sessions cannot decide.
- Events are never edited; a correction is a new event.

## If something goes wrong
- **Record changed warning:** someone acted at the same time; choose **Reload** and repeat the step.
- **Not configured error:** the profile must be approved first.
- **Offline:** try again when connected.

## Related pages
