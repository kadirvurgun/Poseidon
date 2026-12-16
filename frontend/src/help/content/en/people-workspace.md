---
key: people-workspace
title: People and organization
roles: [Shore Operations, Tenant Admin]
permissions: [hr.person.read, hr.employment.read, hr.legal_entity.read, hr.organization.read, hr.leave.read, hr.absence.read, hr.leave.calendar.read, hr.contract.read, hr.transfer.read, hr.shift.roster.read, hr.shift.template.read, hr.contract.document.read, hr.rule.read, hr.shift.self]
related: [crew-assignments, companies, user-admin]
screenshots: []
reviewed: false
---
## What this page is for
This page keeps the basic HR records: people, employment, companies, departments and the positions declared on each vessel. The **Leave** section adds leave requests, leave balance and actual absence. The **Contracts and changes** section adds contracts, leaving and company transfers. The **Shifts** section adds shift plans for shore staff and their actual attendance. The page answers: "Who works for which company, since when, and in which unit?" There is one record per person. A seafarer on a vessel's crew roster and the person on this page are the same record.

## Who uses it
- **HR:** adds people, employment and department drafts and corrects company details.
- **An approver other than the preparer:** verifies people and approves employment and departments.
- **HR and a second authorized person:** one prepares a leave request, a balance entry or an absence, the other decides.
- **For a contract, a leaving plan or a transfer:** people who never wrote or changed it decide. A company transfer needs two of them.
- **A planner and a second authorized person:** one prepares shift templates, shift plans and attendance, the other approves, publishes or verifies.
- **A person with a linked account:** sees and answers only their own published shifts.
- Other authorized users only read.

## Before you start
- HR information belongs to the whole company, so you need tenant-wide access in addition to the HR permissions.
- What you see depends on your permissions. A section you may not read says "Not visible with your permissions."
- Leave has its own permissions. Seeing employment does not let you see leave, and seeing who is away does not show the leave type or the reason.
- Contracts and company transfers have their own permissions too. Leaving plans are shown to everyone who may see employment.
- Shifts have their own permissions too. A conflict with leave, absence or a vessel assignment is shown only if you may see that record.
- **My shifts** needs its own permission and a confirmed link between the account and the person. It shows nobody else's attendance or absences.
- Names are stored encrypted and appear only with the crew identity permission. Without it you see "Name hidden".
- Pages can be changed only with a live server connection.

## Step by step
1. In **People**, search by name or employee number, or filter by **Person type**, **Record status** and **Company**. The list follows your choice at once. The row menu offers **View** and, if you may change the person, **Edit**. The search text is not kept in the address bar.
2. Open a person to see the person card: type, record status, employment, assignments, crew records and history.
3. To add someone who is not listed, press **Add person**. Choose the type and the **Source**, then press **Save draft**.
4. Another authorized person checks the record and presses **Verify person record** with a reason.
5. On the person card open **Add employment**. Choose the company, employee number and employment type. Enter the time zone and the start, then press **Save draft**.
6. Open the employment. Another authorized person presses **Approve** and writes a reason. To finish it later, follow steps 22 to 24.
7. In **Organization** open a company. Complete its details, registration identifiers and company roles. **Missing before activation** lists what is still needed.
8. Under **Departments** press **Add department**, enter a code and a name and, if needed, the parent department. Another authorized person approves the draft.
9. In **Positions** see the positions declared on each vessel. They are changed on the crew roster.
10. Open **Leave**, then **Leave types**. Press **Add leave type** and choose the company, a code, a name and whether a balance is kept. Another authorized person approves it.
11. For a leave type with **Company balance**, open the employment and press **Leave balance**. Press **Enter balance**, choose **Opening balance** and enter the minutes, the date and a document number. Another authorized person approves it.
12. In **Leave requests** press **New leave request**. Choose the company and the person, then the leave type, the start and the end. Enter **Working minutes** if a balance is kept. Press **Save draft**.
13. Open the draft and press **Submit for approval**. Another authorized person opens the request and presses **Approve**, or **Reject** with a reason.
14. To cancel approved leave that has not started, press **Request cancellation**. Another authorized person approves or refuses it.
15. When somebody was really absent, open **Absences** and press **Record absence**. Enter the real times. Link the approved leave if there is one. Another authorized person presses **Verify absence**.
16. If the end was left empty, press **Record return** when the person is back. Another authorized person presses **Verify return**.
17. In **Who is away** choose a company and a week. Each day shows approved leave as **Plan** and recorded absence as **Actual**.
18. Open **Contracts and changes**, then **Contract types**. Press **Add contract type** and choose the company, a code and a name. **Notice days** is optional and only sets when a reminder appears. Another authorized person approves the type.
19. In **Contracts** press **New contract** and choose the person. Enter the contract type, the code, the first and the last day. Enter the document source and its number, then press **Save draft**.
20. Open the draft and press **Submit for approval**. Another authorized person presses **Confirm document**, then **Approve contract**. They can also press **Return for correction**.
21. To change an approved contract, press **Prepare renewal** or **Prepare correction**. Both create a new version. To end a contract early, press **Request end of contract**; another authorized person decides.
22. To end an employment, open it and press **Plan end of employment**. Enter the end and the reason, press **Save draft**, open the plan and press **Submit for approval**.
23. Read **Records that still depend on this employment**. Open each record and settle it on its own page. Another authorized person then presses **Approve**.
24. At or after the end time, press **Carry out**. Only now is the employment ended.
25. To move a person to another company, first add a draft employment in that company on the person card. Open the current employment and press **New company transfer**. Choose the draft, the reason and the checklist number.
26. Submit the transfer. One authorized person presses **Approve for leaving company**, a different one **Approve for receiving company**. After the transfer time, press **Carry out**.
27. Open **Shifts**, then **Shift templates**. Press **Add shift template**. Enter the company, a code, a name, the start and end time and the number of people needed. Another authorized person presses **Approve**.
28. In **Shift plans** open **New shift plan**. Choose the company, the department if needed, the first day and the last day. Press **Save draft**.
29. Open **Add shifts**, choose the template and tick each day. Then open **Assign a person**, choose the employment and tick the shifts.
30. If the plan says that it cannot be sent, correct what it names. Then press **Submit for approval**.
31. Another authorized person opens the plan and presses **Publish**, or **Send back** with a reason.
32. To change a published plan, press **New version**. Change the copy and send it for approval. The published version stays in force until the new one is published.
33. After the shift has started, open the published plan and press **Attendance**. Press **Record attendance**, enter the real times and the source. Another authorized person presses **Verify attendance**.
34. Open **Settings** to enter the company's own rules. Choose the company, choose **Leave entitlement** and enter the code, the name and the first day. Then enter the leave type, the leave year and the minutes for each step of service. Press **Save draft**. Another authorized person presses **Approve**.
35. To change an approved setting, press **Prepare new version** and enter a later first day. Earlier results keep the version they were calculated with. **Retire** ends the whole setting today, with all its versions. A new setting of the same kind starts tomorrow at the earliest.
36. Open **Leave balance** of an employment and press **Calculate leave**. Enter the last day. Another authorized person checks the calculated minutes and presses **Approve**.
37. To add the file of a contract, open its draft. Under **Contract document** choose the file and press **Add document**. Anyone who may open contract documents presses **Open document**.

38. To enter working time rules, open **Settings** and choose **Working time**. Enter the company's own limits, rest, break, overtime values and holidays. Leave empty what the company does not state. Another authorized person presses **Approve**.
39. To add repeating shifts, open the draft plan and then **Add a weekly pattern**. Choose the template, the days of the week and the period. Choose whether company holidays are left out.
40. To let a person see their own shifts, open the employment. Under **Account for own shifts** press **Link an account**. Another authorized person presses **Approve link**.
41. With a linked account open **Shifts**, then **My shifts**. Press **I will come** or **I cannot come**. After the shift check the recorded times and press **These times are right** or **These times are wrong**.
42. To swap, press **Ask for a swap**, choose the colleague's shift and a reason. The colleague presses **Agree** on their own page. The planner then presses **Approve swap** on the plan.
43. If somebody did not come, was late or left early, open the published plan and press **Report an absence**. Another authorized person presses **Confirm report**.
44. To take over hours from another system, open **Attendance** and press **Import attendance from a file**. Enter a file number and choose the CSV file. Another authorized person verifies every record.
45. To correct a verified record, press **Correct verified attendance**. The old record stays valid until another person verifies the new one. If a confirmed absence was wrong, a person who did not report it opens the plan and presses **Report is not right**. Attendance can then be verified.
46. When the period is over, press **Ask to close**. Another authorized person presses **Close period**, or **Do not close** with a reason. **Open again** makes corrections possible.
47. **Hours** shows planned, worked and overtime hours for each person. **Download hours (CSV)** saves the list without names.
48. To record a department, position or manager, open the employment. Under **Department, position and manager** press **Plan a change**. Choose the department and the role, write the position, choose the manager and enter the first day. Press **Save draft**, then **Submit for approval**.
49. Another authorized person presses **Approve**. The earlier place ends the day before. The company page lists the current **People by department**.
50. To enter what must be settled when somebody leaves or moves, open **Settings** and choose **Checklist for leaving, transfer or change**. Choose its use and write the items. Another authorized person presses **Approve**.
51. Open the leaving plan or the transfer and press **Start checklist**. Press **Mark as done** for each item and enter a reference if there is one. **Carry out** appears only when every required item is done.
52. **Contracts that need action** on the contracts page lists contracts that end soon or have passed their last day. Prepare a renewal or plan the end.

## What the states mean
- **Draft:** prepared but not verified or approved.
- **Verified:** a second person checked the person record. Changing the person type returns it to Draft.
- **Active / Ended / Cancelled:** the approved employment runs, has finished, or was withdrawn as a draft.
- **Retired:** the department or identifier is no longer used. Its history and code stay.
- **Waiting for approval:** a leave request or a balance entry was sent and a second person has not decided yet. The minutes of a waiting request are already held back from the balance.
- **Cancellation requested:** the leave is still valid until a second person approves the cancellation.
- **Balance not configured:** no approved opening balance exists. It means neither zero nor unlimited.
- **Calculated leave:** the minutes come from an approved company rule. The entry shows the rule, its version and its days.
- **Recorded, not verified / Return not verified:** one person entered the absence or the return, and a second person has not checked it.
- **Document not checked:** the document number was entered, but nobody else has confirmed it.
- **Scanned and stored:** the file passed the virus scan. This does not mean that its content was checked.
- **Replaced / Ended early:** a newer contract version was approved, or the end of the contract was approved. The old content stays readable.
- **End requested:** the contract is still valid until a second person approves the end.
- **The contract period has passed:** the last day is over. The employment continues until its own plan is carried out.
- **Notice days not configured:** the company entered no reminder period. POSEIDON does not fill one in.
- **One side approved:** a company transfer still needs the second approval.
- **Carried out:** the leaving plan or the transfer has changed the employment.
- **Waiting for publication:** the shift plan was sent and is not in force yet.
- **Published / Replaced:** this version of the shift plan is in force, or a later version took its place.
- **No record:** nobody has entered attendance for this shift. It does not mean that the person was absent.
- **Outside the company limits:** the plan breaks a value of the company's own working time rule. It cannot be sent or published.
- **Agreed, waiting for the planner:** both colleagues want the swap, but the plan has not changed.
- **Reported, not confirmed:** one person reported an absence, and a second person has not checked it.
- **Correction waiting for verification:** the verified record is still the valid one.
- **Closing requested / Closed:** somebody asked to close the attendance, or it is closed and cannot be changed.
- **Unknown:** the end or the break is missing, or no overtime rule applies. It does not mean zero.
- **Starts later / Current / Past:** the approved place has not begun, applies today, or has ended.
- **Required items are still open:** the leaving plan or the transfer cannot be carried out yet.
- **No approved checklist:** the company asks for nothing here. It does not mean that everything is settled.
- **Not set up:** the company has no such rule, so nothing was checked against it.
- **Not recorded:** nobody has entered this information. It is not a negative answer.
- **Name hidden / Name not recorded / Name cannot be read:** you may not see the name, no name was entered, or the protected storage cannot open it.

## What you cannot do / caution
- You cannot approve or verify a record you prepared yourself. A department or leave draft that you edited once stays yours, even if somebody else saved it later.
- Only an account that belongs to a person can approve, reject or verify.
- For contracts, leaving plans and transfers this also applies if you changed only an earlier version.
- An approved contract is never edited. Prepare a correction instead.
- Ending an employment does not close open leave, absences, assignments or contracts. They are listed and somebody must settle each one. An approved assignment after the end blocks the plan.
- A leaving plan lists a department without a new head, people who need a new manager and the account link. Settle each one on the employment page. Access rights are removed on the Users and permissions page.
- A checklist records what people confirmed. It removes no access, returns no equipment and closes no record.
- The person who leaves or moves cannot confirm the own checklist or approve the own place.
- Legal notice periods and severance are not calculated. Leave balance is shown on the leaving plan and the transfer, but it is not paid, closed or moved.
- A move inside the same company is not a company transfer. Record it under **Department, position and manager**. It changes neither the contract nor crew duty.
- For shifts this includes everybody who ever changed the content, not only the last person.
- An approved department is not edited or moved here. That needs an approved organization change, which is not available yet.
- A department gives no access rights. Access is granted on the Users and permissions page.
- Do not write health, identity document or other personal details in reasons or source references.
- Records are not deleted. A mistaken record is cancelled, ended or retired and stays in the history.
- Leave is calculated only with the company's own approved rule. POSEIDON does not know the law and does not check the rule against it.
- Working minutes of a request are entered by people.
- Leave that has started cannot be cancelled. A submitted request is not edited: withdraw it and make a new one.
- An approved leave plan does not prove an absence, and an absence does not change the plan or the balance.
- Approving leave does not change crew duty, assignments or vessel readiness. Change the crew plan separately.
- Never enter an illness, a diagnosis or a medical document. References are short document numbers without spaces.
- Pay, bank details and identity numbers are not kept on this page. A contract holds its dates, type, document number and, if added, its file.
- A contract file can be added only to a draft. Only people with the separate right to open contract documents see its content.
- Shifts are checked only against the company's own approved **Working time** setting. POSEIDON does not know the law, and a published plan does not prove that it follows the law.
- Overtime is shown as hours only. No pay is calculated, and the download contains no money.
- Nobody decides about a swap, an absence or attendance of their own, or one they asked for, agreed to or entered. This stays so after the account link has ended. A person who entered attendance cannot close the period.
- An answer such as **I cannot come** does not change the plan. The planner changes it or approves a swap.
- Choose only a general reason for an absence. Never enter health details.
- Shifts are for shore staff. Do not enter crew hours here. They belong on the crew work and rest screen.
- A shift that has started is not added, changed or removed. Record what really happened as attendance.

## If something goes wrong
- **The person record is not verified:** employment can be approved only after the person is verified.
- **The company has no employer role for the whole period:** add the employer role to the company first.
- **This department code was already used:** choose another code; codes are never reused.
- **The start date is in the future:** approve the department on or after that date.
- **The person already has leave in this period:** withdraw or cancel the other request, or choose other dates.
- **No approved opening balance exists for this leave type:** enter the opening balance and have it approved first.
- **No approved company rule for this leave type applies:** press **Open settings** and enter the rule, or ask the person who may do so.
- **The employment began before the first rule:** enter an approved opening balance. Calculation starts the day after it.
- **The records changed after the calculation:** reject the entry and calculate again.
- **The balance is not enough for this request:** check **Leave balance**; waiting and approved requests are already deducted.
- **The file was not accepted:** check that it is a sound PDF, PNG or JPEG file and within the size limit. Then choose it again.
- **Files cannot be added or opened now:** ask the system administrator to set up the file storage and the virus scanner.
- **The document has not been checked by another person:** the approver first presses **Confirm document**.
- **The person already has a main contract in this period:** end or correct the other contract, or choose other days.
- **The dependent records changed after submission:** the approver returns the plan. Check the list again and submit it again.
- **An approved assignment continues after the end / The person still has assignments after this end date:** change the assignment on the crew assignments page first.
- **This time is still in the future:** carry out the plan or the transfer at or after that time.
- **This employment is part of an open company transfer:** finish or withdraw the transfer first.
- **Some places are not filled:** assign more people, or remove the shift and add it with a smaller number.
- **A person is not available at that time:** the person has approved leave, a verified absence or a vessel assignment. Choose somebody else.
- **The end is not known yet:** enter the end of the attendance before another person verifies it.
- **The plan is outside the limits that the company entered:** read **Outside the company limits** and give the shift to somebody else, or change the times.
- **Nothing was imported:** correct the lines that are named and send the whole file again.
- **Your account is not linked to a person:** ask the personnel office to link it.
- **The person says these times are wrong:** press **Correct**, enter the right times and let the person check them again.
- **Some shifts have neither verified attendance nor a confirmed absence:** enter and verify the attendance or report the absence before closing.
- **This department already has a head on that day:** first plan the change of the present head.
- **The chosen manager already reports to this person:** choose somebody else.
- **An active department is needed:** add the department on the company page and have it approved.
- **Start the company checklist first / Required items of the company checklist are still open:** open the plan, start the checklist and settle each required item.
- **The record changed meanwhile:** press **Refresh** and make the change again.
- **The outcome is unknown:** press **Try again**. The same request is not recorded twice.

## Related pages
