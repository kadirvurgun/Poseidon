---
key: operational-downtime
title: Operational downtime
roles: [Master, Chief Engineer, Technical Superintendent, DPA]
permissions: [operations.downtime.read, operations.downtime.write, operations.downtime.review]
related: [defects, work-order-center, engine-daily-log, today]
screenshots: []
reviewed: false
---
## What this page is for
This page records a ship's **declared operational interruptions** (downtime) together with their source lineage. It answers: "Which interruption was declared on this ship, when, for what cause and linked to which defect or work order, and where are its review and closure?" The page does not decide loss of hire entitlement, safe service or any safety release.

## Who uses it
- **Chief Engineer / Technical Superintendent:** to record downtime caused by a technical failure or maintenance and link it to the defect or work order history (13.03 §5).
- **Master:** to follow the operational impact of downtime and review it when appointed (13.03 §2).
- **Appointed reviewer (Master, Chief Officer, Chief Engineer, Fleet Manager, DPA):** to verify, return for correction or close a downtime record.

## Before you start
- **Fields that link to another record** (voyage, defect, work order, event, claim evidence) are chosen from a list by name. You need the read permission of that module; without it the form says so and the field can stay Unknown.
- In the top context bar, check that the **right company** is selected; the page lists only ships in your scope.
- Reading needs downtime read access; opening a draft needs write access. Review actions also need review access and a current duty appointment for this ship.
- To open linked downtime, you can use **Open linked downtime draft** on a defect or work order page.

## Step by step
1. The page lists the downtime records of every ship you can see; for one ship use the **Vessel** field above the list. A row opens the record to read; **Edit** appears only on an open draft. **Cancel record** (with a reason) is offered only for an open draft without claim evidence that was never verified. A record that another record in use names cannot be cancelled; take the link out there first.
2. Narrow the list with the search field and the column filters.
3. For a new record, press **New** and choose the ship if asked.
4. Type the values you know into the fields. A field left empty counts as not entered. If you do not know the value of a required field, tick **Unknown** next to it.
5. In "Interruption start" and "Interruption end", pick the date and time in your local time; the zone is named under the field. A value recorded earlier with seconds or another offset is shown beside the field exactly as recorded and stays so until you pick a new time.
6. Press **Save draft**. An incomplete draft can be saved.
7. While the draft has unsaved changes, the buttons of **Downtime review and closure** wait and show "Save the draft first". In **Downtime review and closure**, link claim evidence with **Select evidence** if needed, then press **Submit for review**.
8. If you are an appointed reviewer, choose your "Appointment" and use **Verify**, **Return for correction** or **Close**. A verified record can also be returned, for example when its voyage was cancelled afterwards; it is then corrected, submitted and verified again.
9. Review earlier revisions under **Immutable draft history**.

## What the states mean
- **Draft / Review required:** the recorded content is unassessed. The reasons are under "Why this draft remains unassessed".
- **Not submitted / Open / In review:** the lifecycle state of the record.
- **Verified (human):** an appointed person other than the recorder verified it. Completed is not Verified (13.03 §1).
- **Closed:** the downtime was closed. Verified closure is not a safety release.
- **Unknown:** the value was not declared or could not be determined. Unknown does not mean "No" or "Not applicable".
- **Loss of Hire candidate:** Yes or No is what a person stated in the record. Without a statement the system shows only that a review is needed. It states no entitlement or amount.
- **Duration:** the recorded interval in hours and minutes; an unassessed engineering observation; it does not replace the declared minutes.

## What you cannot do / caution
- Whoever recorded the downtime cannot verify or close it; another appointed person must.
- Submit, verify and close are not possible while required facts are missing.
- Linking claim evidence is not verification.
- Only safety reports that were submitted with a name can be linked as an event. Confidential reports are never offered.
- No description, time or closure decision is copied from the owning source (defect, work order); only the exact revision link is kept.
- Offline, current sources cannot be read and there is no offline storage; your entries stay only in the open page.

## If something goes wrong
- **The linked record is not available to you:** the message starts with the name of the field. Choose that link again; the rest of your draft is kept.
- **The save outcome is unknown:** your original command is protected. With the same account, use "Retry exact downtime command".
- **The saved draft changed:** someone else changed the record. Your entries are kept; use "Read current draft" to reload, or discard.
- **Downtime records or current access are unavailable:** check your role and vessel context; contact your tenant administrator if needed (13.03 §10).
- **The source changed:** use the current revision of the owning source for a new draft.
- **Command not accepted:** report it to support with a screenshot, the time and your steps.

## Related pages
