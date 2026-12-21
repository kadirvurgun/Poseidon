---
key: watchkeeping
title: Watchkeeping and rest
roles: [Master, Crew / OOW, Shore Operations]
permissions: [crew.read, crew.work_rest.read, crew.work_rest.write, crew.work_rest.verify]
related: [fatigue-intelligence, crew-eligibility]
screenshots: []
reviewed: false
---
## What this page is for
Records the work and rest periods of the crew as they happened and has another person verify them. From the verified records it calculates the rest in any 24 hours and any 7 days.

## Who uses it
- **Officer or appointed crew:** records the periods and submits them.
- **Another authorized person, who did not prepare the record:** checks and verifies it.
- **Master:** sees what is missing and who is below the stated minimum.

## Before you start
- You need permission to read work/rest records and access to the vessel. Recording and verifying are separate permissions.
- The person must have an assignment on this vessel that covers the times.
- All times are UTC. Convert a sheet kept in ship's time first.

## Step by step
1. Choose the vessel. Without dates, the last seven complete days are shown.
2. Open **Add work and rest record**. Choose the person and enter the start and end of the record.
3. Use **Add period** to enter work and rest in order. Leave time you do not know empty. Press **Save draft**.
4. Open the record in the list, check it and press **Submit**.
5. Another authorized person opens it, confirms the check and presses **Verify**. If something is wrong, they write a reason and use **Send back**.
6. If you find an error in a verified record, write a reason and use **Reopen**.

## What the states mean
- **No verified record:** there is nothing to calculate.
- **Record incomplete:** part of the period is not recorded; that time is not counted as rest.
- **Below the stated minimum:** in a completely recorded period the rest is below the limit shown.
- **Stated minimum met, rules not approved:** the total is above the limit, but the company has no approved rest rule, so no compliance result is given.
- **The rest hours meet the approved company rule:** a complete verified record of the last 7 days keeps every limit of the rule that a second person approved (**Hours of rest** on the company rules page).
- **How the 24 hours are counted:** the approved rest rule must name one of two methods and the flag guidance it follows. With both, the total rest is checked in every 24 hours and every 7 days. The method only decides which 24 hours are used to judge that the rest has at most two parts and one of them is long enough. The system does not know which method your flag accepts.
- **From the start or the end of work:** 24 hours forward from each start of work and 24 hours back from each end of work.
- **Ending at any moment:** every possible 24 hours. When only the edge of the 24 hours cuts a rest into a third part, the result is **A person must check how the rest is divided** and stays unknown.
- **Shortest period that counts as rest:** the approved rest rule must also name it, from 1 to 6 hours. MLC 2006 Standard A2.3 says that short breaks are not rest but gives no length: the number is your company's choice, not a quoted legal value. A shorter period that is recorded as rest counts as work in every check. Without it the result is **The approved rest rule does not say which shortest period counts as rest** and stays unknown.
- **The approved rest rule does not say how the 24 hours are counted:** an older rule has no method. The result is unknown until a new version with a method is approved by a second person.

## What you cannot do / caution
- Never fill missing time with rest; write only what happened.
- You cannot verify a record that you recorded, submitted or reopened at any time, even before an earlier verification.
- One person cannot have two records for the same time, not even on another vessel.
- Do not write health information or the reason for an illness.
- Confirmation by the person concerned is not recorded yet. Your duty to keep and sign the official record on board remains.

## If something goes wrong
- **Check the person and the times:** periods must be in order, must not overlap, and must lie inside the record and in the past.
- **Another record of this person covers part of this time:** find that record in the list and correct it.
- **The period is outside the person's assignment:** check the assignment dates.
- **The outcome is unknown:** press **Try again**. The same request is not recorded twice.

## Related pages
