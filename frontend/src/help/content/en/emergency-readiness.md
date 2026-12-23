---
key: emergency-readiness
title: Emergency readiness
roles: [Master, DPA / HSEQ, Chief Engineer]
permissions: [equipment.read, maintenance.read, defect.read, hse.emergency.read, hse.emergency.write, hse.emergency.approve, hse.emergency.support, hse.emergency.dpa.acknowledge]
related: [asset-reliability, defects, safety-command]
screenshots: []
reviewed: false
---
## What this page is for
Keeps the muster lists, drills and requests to the shore office of a vessel, and shows whether the DPA has seen the latest decision of the Master. It also shows the maintenance and defects of critical equipment.

## Who uses it
- **Master:** prepares muster lists and drills and asks for shore support.
- **DPA / HSEQ:** names the person ashore who helps and acknowledges the decision of the Master.
- **A second person with the approval permission:** approves lists and reviews drills.
- **Chief Engineer:** sees the records of critical equipment together.

## Before you start
- The equipment read permission (`equipment.read`) is needed for the equipment list.
- The lists, drills and requests need `hse.emergency.read`; entering them needs `hse.emergency.write`.
- Approving needs `hse.emergency.approve`, shore work `hse.emergency.support` and the acknowledgement `hse.emergency.dpa.acknowledge`.
- A date for the next drill needs the company rule **Drill intervals**, approved by a second person.
- Choose a vessel first. Without a vessel the page only shows the vessel list.

## Step by step
1. Choose the vessel.
2. Read the overview: the approved list, the last drill and the next drill of every emergency.
3. Prepare a muster list with **Add: Muster list**. A draft may be incomplete. Choose people and equipment by name.
4. Use **Submit for review**. Another person approves or returns the list with a reason.
5. Plan a drill, then use **Record as carried out** and enter attendance, equipment results, findings and lessons. Submit it for review.
6. For help from shore, add a **Shore support** request. The office assigns a person, who reports when it is done. The ship accepts or returns the result.
7. The DPA uses **Acknowledge** below the latest decision of the Master.
8. Open a defect or an equipment card from the list of critical equipment.

## What the states mean
- **Warning about undeclared criticality:** this equipment is not in the list but may be critical.
- **No approved list:** no list of this emergency was approved yet.
- **Needs attention:** a drill is overdue, never took place, its result was not fully met, or a critical finding has no closed safety event.
- **Unknown:** the company has not set a drill interval.
- **List approved and drilled:** an approved list and a reviewed drill inside the interval exist. It does not mean that the ship is ready. A drill held on an older list, or without a list, shows **Last drill not on the current list**. Only a completed drill with somebody present and an assessed result counts.

## What you cannot do / caution
- This page does not say whether the ship is prepared for an emergency, and it does not change the departure assessment.
- Nobody who wrote, changed or submitted any version of a list approves it. The leader of a drill does not review it. A drill or departure information recorded by mistake is withdrawn with a reason; it stays in the history.
- A request to the shore office cannot be changed after it was sent. Cancel it and send a new one.
- An acknowledgement approves nothing.

## If something goes wrong
- **The linked record is not available:** the named person, equipment or record was withdrawn or ended. Choose it again and save.
- **Another person has to decide:** you worked on this record. Ask a colleague with the approval permission.
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
