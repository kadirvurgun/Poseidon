---
key: watch-handover
title: Watch handover
roles: [Master, Crew / OOW, Chief Engineer]
permissions: [directory.read]
related: [operations-workspace, deck-daily-log, engine-daily-log, watchkeeping]
screenshots: []
reviewed: false
---
## What this page is for
On this page the outgoing officer prepares and offers a **handover record**, and the relieving officer accepts it or sends it back. The page also shows the handover notes written in the deck and engine logs.

## Who uses it
- **Master and Chief Officer:** to prepare, take over and go through deck handovers.
- **Chief Engineer:** to prepare, take over and go through engine handovers.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- The page covers ships only; tugs are not listed.
- You need `operations.watch.read` to see handover records, `operations.watch.prepare` to prepare them and `operations.watch.accept` to accept them or send them back. To write, the vessel must be in your edit scope.
- You need crew read permission to choose the officers by name.

## Step by step
1. The page lists the records of every vessel you can see, with a **Vessel** column. To look at one vessel, choose it in the **Vessel** field above the list; no vessel is selected for you. Opening a row, or **View**, shows the record to read; **Edit** appears only on an open draft. An offered or accepted handover is never deleted. **Cancel record** (with a reason) is offered for a draft that was never accepted and never sent back. A handover that the relieving officer sent back carries that officer's decision and stays: correct it and offer it again.
2. Press **New**, choose the vessel if asked, fill in the fields and press **Save**. Write "none" if there is nothing. Times are in UTC.
3. When no field is missing, check the record and press **Offer the handover**. A watch that has not started cannot be offered.
4. The relieving officer opens the record with their own account, confirms that the standing orders were read and presses **Accept the handover**. If something is missing or wrong, they write a reason and use **Send back**.
5. If an accepted record is wrong, press **Start a correction** and write a reason. The new version needs both signatures again.
6. With one vessel chosen, read the log handover notes below the list. If it says **the text is shortened here**, open the record.

## What the states mean
- **Draft:** the record is being prepared; nothing has been handed over.
- **Offered:** the signature of the relieving officer is missing.
- **Sent back:** the relieving officer returned the record with a reason.
- **Accepted:** two different accounts signed. This version never changes again.
- **Declared:** the value was written in a log or record; it is not verified.
- **The record could not be read:** the log fields could not be decoded; open the record on its own screen.

## What you cannot do / caution
- You cannot accept or send back a handover that you wrote, offered or corrected at any time, even before an earlier acceptance.
- Only an account that belongs to a person can offer, accept, send back or correct a handover.
- An acceptance is the signature of the relieving officer. The product does not compare it with rest hours, the duty plan or the technical condition, and it does not prove fitness for duty.
- A handover note in a log is not an accepted handover.
- Hand over the watch with the procedure of the ship. The record writes nothing to the work and rest records or to a log.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
