---
key: arrival-readiness
title: Arrival preparation
roles: [Master, Crew / OOW, Shore Operations]
permissions: [directory.read, operations.voyage.read, operations.arrival.read, operations.arrival.assess, operations.arrival.decide]
related: [tenant-configuration, operations-workspace, voyage-live, certificate-command-center, pms-command-center]
screenshots: []
reviewed: false
---
## What this page is for
On this page an **arrival assessment** is recorded for one voyage and the Master writes a separate arrival decision. The page also collects the records to look at before arrival: latest noon reports, certificate exceptions, overdue critical maintenance, open defects, risk assessments, safety actions and port events.

## Who uses it
- **Master and Chief Officer:** to see open records in the arrival preparation meeting.
- **Shore Operations:** to see the topics that need support.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- The page covers ships only; tugs are not listed.
- You need `operations.arrival.read` and `operations.voyage.read` to see assessments, `operations.arrival.assess` to record one and `operations.arrival.decide` to write a decision.
- For a decision you must also be appointed as **Master** for the arrival of this ship. A departure appointment is not enough.
- The voyage must be **Planned** in the voyage center.
- The company must have an approved **Arrival checklist** on the **Company rules** tab of **Parameters and system definitions**. Without it the Master can record only Hold or Deny.

## Step by step
1. The page lists the voyages of every vessel you can see, with the latest arrival assessment and the latest record of the Master. For one vessel use the **Vessel** field above the list; no vessel is selected for you. Assessments and decisions are read only; they are never edited or deleted.
2. Open the row of the voyage, open **Assess the arrival now** and answer every question of the company checklist. Choose unknown when you do not know. The server also reads the source records and stores the open points.
3. Read the list of **Open points**. **Access required** means that you may not read the source of that topic; ask a person who may.
4. Close open records on the screen that owns them and assess again.
5. The appointed Master can record **Hold** or **Deny** with a reason.
6. When a release is possible, a **Release** form opens. The Master writes a reason and one safeguard for each open point that the checklist allows to accept.

## What the states mean
- **Blocked:** at least one source has a known failure.
- **Review required:** there is no known blocker, but points are open. It does not mean ready.
- **Ready:** every point of the company checklist and of the sources has a positive result. It is not a release.
- **Outdated:** the voyage changed or a newer assessment exists. Assess again.
- **There is no open record in this list:** the source was read and no open record was found. This does not prove that there is no work to do.
- **This module has no record yet:** the state is unknown, not zero.

## What you cannot do / caution
- The page never releases by itself. A release is the decision of the appointed Master, and the person who recorded the assessment cannot give it.
- A known failure always blocks the release. An unknown point needs a safeguard or keeps the release closed.
- The checklist is defined by the company. It is not an expert approval and does not replace a permission of the port.
- A release ends when its time is over, when the voyage changes or when a newer assessment exists. The sources are read again at the release. If a point opened after the assessment, assess again.
- Confidential safety reports are never part of an assessment. The list says so every time, whether such reports exist or not.
- A departure approval cannot be used for an arrival.
- A recorded assessment or decision cannot be changed or deleted.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
