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
The page opens with the **cyber cases** of every vessel that you can see; when you choose a vessel it shows only the cases of that vessel. It also lists the open safety events whose type is **Cyber**, with their actions. A case coordinates the cyber work; the safety event stays the main record of what happened.

## Who uses it
- **Master:** to open a case, to propose a containment and to authorize a measure on an OT system.
- **DPA:** to assess a case that other people wrote, to authorize a containment, and to accept the restoration and the closure.
- **Support / Engineering:** to see the actions that are still open.

## Before you start
- For the cases you need `cyber.incident.read`; to write `cyber.incident.write`, to decide `cyber.incident.decide`, and to authorize on board `cyber.ot.authorize`.
- The steps use three company rules: the severity scale, the response method and the rule for restoring and closing. The page names a missing rule and leads to the place where it is entered. A rule also names who may approve.
- For the safety events you need `hse.safety_event.read`. Confidential reports never appear on this page and are never counted here.
- Choose a ship to open or change a case.
- Rights are granted one by one, never as a bundle. `cyber.ot.authorize` in particular is given to each person on board separately. Whoever wrote or changed the case, or carries out a measure, cannot authorize, return, reject, confirm or deny measures of this case. A case on a ship system therefore needs three people with rights: the writer, the decider and the person on board. A pure IT case needs two.
- In the fictional example the closure rule has a monitoring time of 60 minutes. Your own rule sets its own time.

## Step by step
1. In a real emergency, act first by the procedures of the ship. Write the case afterwards.
2. Open the page and press **New** above the list; choose the vessel it is for. When a vessel is already chosen the button is called **New case**.
3. Write a summary and what you saw first. If the time is not certain, write why. Link the safety event if there is one, then press **Save**.
4. A person who prepared nothing in the case uses **Assess the case** and records the severity, the effect on safety and the effect on personal data.
5. If something has to be isolated, use **Propose a containment**. For an OT system the responsible person on board answers the questions of the method first. Then another person authorizes the containment, sends it back or rejects it.
6. Carry out the authorized measure by hand, in the time that the page shows. Then record the time and what was seen. Another person confirms the effect.
7. If nothing has to be isolated, a person who prepared nothing records that no containment is needed. This needs linked evidence.
8. Use **Record the restoration** and answer the questions on impact and restoration. Another person accepts it. The monitoring time of the rule starts then.
9. After the monitoring time, use **Request the closure**. Answer the questions on monitoring, personal data and records, and state whether personal data was affected. Another person closes the case.
10. If new facts come up later, use **Reopen** and choose the cause.
11. To change the text of an open case, use **Start a correction** and write a reason. The case then needs a new assessment, and older containments no longer count.

## What the states mean
- **Reported:** the case was written and not assessed.
- **Assessed:** a person recorded the severity and the effects. Without an approved scale the severity stays **Unassessed**.
- **Containment being coordinated:** a proposal exists, or a person decided that none is needed. POSEIDON never sends anything to a system.
- **Restoration in review / Monitoring / Closure in review:** the next person has to check the recorded answers, or the monitoring time is running.
- **Closed:** another person accepted the closure. The rule versions and answers stay in the history.
- **Overdue:** the due date of an action has passed.

## What you cannot do / caution
- A step that is not possible now shows the reason instead of a form. Unknown is never accepted as no effect.
- If a company rule changes, work that was not accepted yet has to be done again with the new version. Nothing is taken over silently.
- An expired authorization cannot be used. Cancel it and make a new proposal.
- If you prepared anything in a case, you cannot decide in it. If you made a proposal, you cannot authorize it or confirm its effect.
- Do not write passwords, keys, network addresses or attack details. The server refuses them.
- A case never closes a safety event and never releases a hold.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **The severity scale has changed:** assess the case again.
- **This safety event already has a cyber case:** open the existing case.
- **A record you expect is not in the list:** lists of events and actions show at most 25 records. Look for the record on the screen that owns it.
- **A measure had no effect:** record a later measure on the same system that works, or decide again that no measure is needed.
- **The restoration needs an authorized measure:** a system that is not clearly IT, or a case without a system, is restored only after a measure **Restore by hand** was authorized on board, carried out and confirmed. If the authorization expired, cancel the measure and propose it again.
- **Evidence is missing, changed or not open to you:** choose current evidence in the restoration step; a decider who cannot open the evidence asks a person who may.
- **Personal data were confirmed as affected:** this stays; only a new assessment changes it.

## Related pages
