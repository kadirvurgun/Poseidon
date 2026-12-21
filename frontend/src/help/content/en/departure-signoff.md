---
key: departure-signoff
title: Departure readiness and Master sign-off
roles: [Master, Shore Operations, Technical Superintendent]
permissions: [departure.readiness.read, departure.decide]
related: [today, fleet, defects, safety-events, certificate-command-center, data-trust-center]
screenshots: [1, 2, 3, 4, 5, 6, 7, 9]
reviewed: false
---
## What this page is for
This page shows an **advisory readiness assessment** for the selected ship and planned departure window, and records the appointed Master's decision. It answers: "What do the crew, technical, statutory, emergency and safety event sources say for this window, and why?" The decision to release, hold or stop the departure belongs to the **Master** (13.03 §2). The system never releases a departure; a recorded sign-off is not a departure clearance.

## Who uses it
- **Master:** to review the assessment and the "Why" list, then record Release, Hold or Deny with a reason (13.03 §2).
- **Shore Operations / Technical Superintendent:** to follow the assessment and recorded Master decisions read-only. Shore staff cannot record a decision in the Master's place.

## Before you start
- In the top context bar, check that the **right company** is selected. The page lists only ships in your scope (13.03 §1).
- You need departure readiness read access to see the page.
- The decide permission alone is not enough to record a decision: you also need a **current Master appointment** for this ship. Without it the page says "You hold no current Master appointment for this ship. Decisions are read-only."

## Step by step
1. The page opens on the **Master decisions** of every ship you can see. A row opens the decision to read; a decision is never edited or deleted. For a new readiness assessment press **New** and choose the ship if asked.
2. In **Planned departure window**, fill in "Departure date" and "Voyage end date" and press **Assess readiness**.
3. In the **Assessment** line, read the state badge, the "Current" or "Forecast" mode, "Assessed at" and "Valid until".
4. In the category list of the Assessment section, check the Crew, Technical, Statutory, Emergency and Safety events results.
5. Read the **Why** list. Each row shows an observation that did not pass, its reason in words and its source. **Open the source** leads to the record or the company setting that resolves it. Review an unexpected row on the source's own page.
6. If the assessment is not current and Ready, read **Why Release is unavailable**. It says when the window is a forecast, lists the categories that do not pass yet with their results, and explains which company setting is missing for Statutory (no approved list of required certificates) and Safety events (no approved severity policy). It only explains the server's categories; it does not change the gate.
7. Under **Master decisions**, see earlier recorded decisions and their validity.
8. If you are the Master, in **Record Master decision** choose Release, Hold or Deny, pick your appointment in "Appointment", write a "Reason" (10–2000 characters) and press **Record**.
9. In **Safety information for the departure**, add the operation and its place, the person in charge, the requirement, the risk assessment, the permit number, the toolbox talk and the weather. People and records are chosen by name. A draft may be incomplete. Submit it for review. Another person with `departure.context.verify` confirms or returns it with a reason. The hazards and controls come from the linked risk assessment, if you may read it. Use **Refresh** to read the assessment again.

## What the states mean
- **Ready:** no recorded source has an observation that did not pass. This is information only; the departure decision is still the Master's.
- **Conditional:** at least one source reports a condition. Release is not offered for this assessment.
- **Not ready:** at least one source returns "Fail". Other categories passing does not offset it.
- **Review required:** at least one input is "Unknown". An authorised person needs to look at it.
- **Pass / Condition / Fail / Unknown:** the category result in the category list. **Unknown** means the source could not be read or has no data; it does not mean "Pass" or "Ready". Emergency passes when every emergency has an approved muster list and an approved drill interval, every person with a duty is on board for the whole voyage, the last reviewed drill is current for the whole voyage and names the equipment that passed, or a drill is planned before the due day, no critical drill finding is open or was taken away by one person without an independent review, and no more than 25% of the crew missed the drills on this ship in the previous month (SOLAS III/19). A missing list, interval or record is Unknown; a person with a critical duty who is not on board, an overdue or never held drill is Fail; a drill that falls due during the voyage without a planned drill, or a person who leaves during the voyage, is a condition. Statutory stays Unknown until a second person has approved the company's list of required certificates. Statutory also includes data trust signals (DATA_TRUST_*); without data trust read access Statutory shows Unknown. Safety events shows Pass only when the safety event source is fully covered and reports no open high-severity event. Without an approved severity policy that defines which open events block departure, Safety events shows Unknown with SAFETY_EVENT_SEVERITY_POLICY_UNCONFIGURED even when no open high-severity event is recorded; review the open events on the Safety events page.
- **Forecast:** the window does not include today. It is a planning forecast only and cannot be released.
- **Current / Stale — inputs changed:** the validity of a recorded decision. When inputs change, the earlier decision becomes stale and is not deleted.

## What you cannot do / caution
- The safety information never changes the readiness result, the assessment or a decision. A permit number is only text and is not checked.
- The system never releases a departure and shows no state as a departure clearance. A recorded decision is the appointed Master's own human record.
- Release can be recorded only for a current READY assessment; every category must pass. While one category does not pass, Release is not offered; **Why Release is unavailable** shows why. Even on Ready the release decision is the Master's; the system approves nothing. "Hold and Deny can always be recorded with a reason."
- A reason is required for every decision. Recorded decisions are not changed; a new decision is a new record.
- You cannot record a decision while the assessment is stale or you are offline; refresh first.

## If something goes wrong
- **You are offline:** the assessment may be out of date and sign-off is disabled. Refresh once you are back online (13.03 §10).
- **You do not have access to departure readiness for this vessel:** check your role and vessel context; contact your tenant administrator if needed.
- **Unexpected readiness:** open the "Why" list; if a source looks wrong, raise it with the control owner or subject matter expert.
- **No medical requirement is defined for a position:** the crew result stays unknown. Enter and approve the medical certificate requirement for that position, then refresh.
- **The outcome is uncertain:** "Retry" sends the same command. Do not write a new decision.
- **The decision history changed / The assessment changed:** use "Reload", review the current assessment, then decide.
- **The command was not accepted:** report it to support with a screenshot, the time and your steps.
- **A change waits for a second person:** one person made the readiness checks ask for less. The earlier state counts until another person confirms.
- **Who confirms:** anybody who did not write the change and has the right for that record. A second account of the same person does not count.
- **Your account is not linked to a person:** confirming a change, verifying a certificate, a crew certificate or a work order, and signing off a competence need an account that HR has linked to a person. HR links accounts to persons on the person's page; until then the page says so and offers no form. Nobody verifies a certificate that they wrote, or a crew certificate of their own, with any of their accounts.
- **A small crew:** the person who confirms does not have to be on board. The technical, crewing or safety office ashore confirms on the same page. When it is not known who wrote a change, anybody with the right can confirm it.

## Related pages
