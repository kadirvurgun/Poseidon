---
key: cyber-incident
title: Cyber incidents
roles: [DPA, Master, Support / Engineering]
permissions: [cyber.incident.read, hse.safety_event.read]
related: [safety-events, cyber-control, cyber-readiness, dpa-dashboard, notification-escalation]
screenshots: []
reviewed: false
---
## What this page is for
This page keeps the **cyber cases** of a ship and lists the open safety events whose type is **Cyber**, with their actions. A case coordinates the cyber work; the safety event stays the main record of what happened.

## Who uses it
- **Master:** to open a case and to propose a containment.
- **DPA:** to assess a case that other people wrote, and to follow the open events.
- **Support / Engineering:** to see the actions that are still open.

## Before you start
- For the cases you need `cyber.incident.read`; to write `cyber.incident.write`, and to assess `cyber.incident.decide`.
- For the safety events you need `hse.safety_event.read`. Confidential reports never appear on this page and are never counted here.
- Choose a ship to open or change a case.

## Step by step
1. In a real emergency, act first by the procedures of the ship. Write the case afterwards.
2. Open the page and choose a ship. In **Cyber cases**, open **New case**.
3. Write a summary and what you saw first. If the time is not certain, write why. Link the safety event if there is one, then press **Save**.
4. A person who wrote no version of the case opens it and uses **Assess the case** to record the effect on safety and on personal data.
5. If something has to be isolated, use **Propose a containment**. Another person sends the proposal back or rejects it.
6. To change the text, use **Start a correction** and write a reason. The case then needs a new assessment.

## What the states mean
- **Reported:** the case was written and not assessed.
- **Assessed:** a person recorded the effects. The severity stays **Not assessed**, because no severity scale has been published.
- **Containment being coordinated:** a proposal exists. Nothing was sent to any system.
- **Overdue:** the due date of an action has passed.

## What you cannot do / caution
- A case cannot be closed and a containment cannot be authorized here. The page lists the sources that are missing.
- If you wrote any version of a case, you cannot assess it. If you made a proposal, you cannot decide about it.
- Do not write passwords, keys, network addresses or attack details. The server refuses them.
- A case never closes a safety event and never releases a hold.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **This safety event already has a cyber case:** open the existing case.
- **A record you expect is not in the list:** lists of events and actions show at most 25 records. Look for the record on the screen that owns it.

## Related pages
