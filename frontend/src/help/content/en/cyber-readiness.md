---
key: cyber-readiness
title: Cyber readiness
roles: [DPA, Master, Technical Superintendent]
permissions: [cyber.readiness.read]
related: [cyber-control, cyber-incident, cyber-readiness-dashboard]
screenshots: []
reviewed: false
---
## What this page is for
This page shows what the cyber records of **one ship** prove, and what is missing. The result is **Met**, **Not met** or **Unknown**. It is calculated again each time the page is read.

## Who uses it
- **Master and Technical Superintendent:** to see which records are missing.
- **DPA:** to prepare the follow-up with the ship.

## Before you start
- You need `cyber.readiness.read`. The lists below the result need the read permission of their own records.
- A source that you may not read is named as a reason. It can only make the result less certain.

## Step by step
1. Open the page and choose a ship.
2. In **Result of the cyber records**, read the result and every reason under it.
3. Open **Cyber controls** or **Cyber cases** to work on a reason.
4. Come back to the page and press **Refresh**.

## What the states mean
- **Met:** the company list is approved; every required control and access review is approved, implemented, recent and has verified evidence; every system that needs one has a recent restore test inside the targets; all systems are classified and no case is open.
- **Not met:** a reviewed control is not implemented, a record states an effect on safety that has occurred, or the newest restore test missed a target.
- **Unknown:** something is missing, too old, not reviewed, not verified or not visible to you.

## What you cannot do / caution
- The page only reads. It gives no score and no percentage, and it releases no ship. **Met** belongs to the company list; it is not a class or flag approval.
- Without an approved list of required controls every ship stays **Unknown**. The list is entered under **Company rules**.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A reason names a source you may not read:** ask a person with that permission to look at it.
- **A system was lowered after the list was approved:** the result stays **Unknown** until a newer list is approved, so a failed test cannot disappear by lowering the system.
- **Linked evidence is not current, not verified or not open to you:** the control counts only with current, verified evidence you may open.

## Related pages
