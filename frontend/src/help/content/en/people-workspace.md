---
key: people-workspace
title: People and organization
roles: [Shore Operations, Tenant Admin]
permissions: [hr.person.read, hr.employment.read, hr.legal_entity.read, hr.organization.read]
related: [crew-assignments, companies, user-admin]
screenshots: []
reviewed: false
---
## What this page is for
This page keeps the basic HR records: people, employment, companies, departments and the positions declared on each vessel. It answers: "Who works for which company, since when, and in which unit?" There is one record per person. A seafarer on a vessel's crew roster and the person on this page are the same record.

## Who uses it
- **HR:** adds people, employment and department drafts and corrects company details.
- **An approver other than the preparer:** verifies people and approves employment and departments.
- Other authorized users only read.

## Before you start
- HR information belongs to the whole company, so you need tenant-wide access in addition to the HR permissions.
- What you see depends on your permissions. A section you may not read says "Not visible with your permissions."
- Names are stored encrypted and appear only with the crew identity permission. Without it you see "Name hidden".
- Pages can be changed only with a live server connection.

## Step by step
1. In **People**, search by name or employee number, or filter by **Person type**, **Record status** and **Company**. Press **Apply**. The search text is not kept in the address bar.
2. Open a person to see the person card: type, record status, employment, assignments, crew records and history.
3. To add someone who is not listed, press **Add person**. Choose the type and the **Source**, then press **Save draft**.
4. Another authorized person checks the record and presses **Verify person record** with a reason.
5. On the person card open **Add employment**. Choose the company, employee number and employment type. Enter the time zone and the start, then press **Save draft**.
6. Open the employment. Another authorized person presses **Approve** and writes a reason. To finish it later use **End record**.
7. In **Organization** open a company. Complete its details, registration identifiers and company roles. **Missing before activation** lists what is still needed.
8. Under **Departments** press **Add department**, enter a code and a name and, if needed, the parent department. Another authorized person approves the draft.
9. In **Positions** see the positions declared on each vessel. They are changed on the crew roster.

## What the states mean
- **Draft:** prepared but not verified or approved.
- **Verified:** a second person checked the person record. Changing the person type returns it to Draft.
- **Active / Ended / Cancelled:** the approved employment runs, has finished, or was withdrawn as a draft.
- **Retired:** the department or identifier is no longer used. Its history and code stay.
- **Not recorded:** nobody has entered this information. It is not a negative answer.
- **Name hidden / Name not recorded / Name cannot be read:** you may not see the name, no name was entered, or the protected storage cannot open it.

## What you cannot do / caution
- You cannot approve or verify a record you prepared yourself.
- An approved department is not edited or moved here. That needs an approved organization change, which is not available yet.
- A department gives no access rights. Access is granted on the Users and permissions page.
- Do not write health, identity document or other personal details in reasons or source references.
- Records are not deleted. A mistaken record is cancelled, ended or retired and stays in the history.
- Contracts, pay, leave and shifts are not kept on this page.

## If something goes wrong
- **The person record is not verified:** employment can be approved only after the person is verified.
- **The company has no employer role for the whole period:** add the employer role to the company first.
- **This department code was already used:** choose another code; codes are never reused.
- **The start date is in the future:** approve the department on or after that date.
- **The record changed meanwhile:** press **Refresh** and make the change again.
- **The outcome is unknown:** press **Try again**. The same request is not recorded twice.

## Related pages
