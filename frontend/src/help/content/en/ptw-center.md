---
key: ptw-center
title: Permits to work
roles: [Master, Tug Master, Chief Engineer, DPA / HSEQ]
permissions: [hse.ptw.read, hse.ptw.write, hse.ptw.approve, hse.ptw.isolation.verify, hse.ptw.gas.record, hse.ptw.close, hse.simops.create, hse.simops.update, hse.simops.submit, hse.simops.review.approve, hse.simops.review.return, hse.simops.review.reject, hse.simops.revise, hse.simops.withdraw]
related: [high-risk-work, risk-assessment, tenant-configuration]
screenshots: []
reviewed: false
---
## What this page is for
The Permits to work page keeps the permits for hot work, enclosed space entry, work at height, electrical work, lifting and similar jobs in one register (50.01 Rev3 N19-N39). Every permit passes these steps: **Application**, **Hazards and controls**, **Isolation**, **Gas test**, **Approval**, **Close-out**. The page records what people declare and decide; it is for information within the ISM/SOLAS context and grants no legal permit.

## Who uses it
- **Master, Tug Master and Chief Engineer:** prepare the application, choose the team and confirm hazards and controls.
- **A person with the approval right:** reviews the prerequisites and approves, returns or rejects the permit. Whoever wrote, submitted or works under the permit cannot approve it.
- **A person with the gas test right:** records gas values, the device and its calibration date.
- **DPA / HSEQ:** follows the stage of permits across the fleet.
- **SIMOPS coordinator (separate right):** approves, returns or rejects the SIMOPS review of overlapping permits. Whoever prepared the review or wrote or works under one of its permits cannot decide it.

## Before you start
- The list of work types and the gas limits are the company's own rules. An administrator enters them on the **Parameters** page and another person approves them. Until then the related check stays **Unknown**.
- The job needs an approved, current risk assessment. A risk approval is no permit.
- Nothing is sent while you are offline.

## Step by step
1. The page lists the permits of every vessel you can see. Narrow it with **Vessel**, **Work type** and **Stage** above the list. A row, or **View**, opens the permit.
2. Open an application with **New** and choose the vessel if asked; enter work type, location, planned period, team and risk assessment, and answer whether isolation and a gas test are needed. **Save draft** always works. **Edit** appears only on a draft or a returned permit. An issued, active or closed permit is locked.
3. In **Hazards and controls** use **Take over from the risk assessment** and mark whether every required control is in place on site.
4. In **Isolation** add every point; one person chooses **Apply**, another person **Verify**.
5. In **Gas test** record O₂, LEL, H₂S and CO, the measuring time and point, the device and the calibration date.
6. In **Application** send the permit with **Submit**. While the application has unsaved changes, **Submit** waits and shows "Save the draft first"; nothing is saved by itself. **Approval** lists the prerequisites; the approval button opens only when all of them are **In order**.
   If other open permits of the vessel overlap the period, **Approval** lists them (an exact equipment register match first). Open a **SIMOPS review**, enter the coordinator, communication, common controls and a measure for each overlapping permit, and submit it; an independent SIMOPS coordinator decides it. Any later change of the overlapping permits makes an approval **Review required**: revise the review.
7. When work starts use **Start the work**; if needed **Suspend** and **Resume**. When work ends use **Hand back the site**, remove the isolation points, and another person chooses **Close the permit**.

## What the states mean
- **Draft / Submitted / Returned / Rejected / Approved, not active / Active / Suspended / Handed back / Closed / Cancelled:** the stored workflow state of the permit.
- **Valid now:** every current prerequisite of an active permit holds. Only this state is shown in green.
- **Review required:** a prerequisite of an active permit no longer holds (for example an outside or old gas reading).
- **Not in force / Expired / Suspended:** the permit cannot be used for work.
- **In order / Missing / Unknown / Blocked:** the state of an approval prerequisite. **Unknown** is never in order.

## What you cannot do / caution
- The system never approves, activates or resumes a permit by itself; a person always decides.
- You cannot verify an isolation you applied or close a permit you handed back.
- Closing a permit removes no isolation; points are removed separately in **Isolation**.
- A gas reading outside the limits keeps the permit from approval and makes an active permit **Review required**.

## If something goes wrong
- **Not every prerequisite is in order.** Read the list in Approval and complete the open item in its step.
- **Someone changed this permit in the meantime.** Choose **Reload**.
- If the work type or the gas limits are **Unknown**, ask your administrator to have the company rule approved.

## Related pages
