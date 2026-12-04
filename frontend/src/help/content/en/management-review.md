---
key: management-review
title: Management review
roles: [DPA, Regulatory / Assurance, Technical Superintendent]
permissions: [governance.read, governance.attendance.read, governance.review.write, governance.review.approve]
related: [tenant-configuration, management-governance, management-of-change, industry-assurance]
screenshots: []
reviewed: false
---
## What this page is for
Use this page to plan the management review of the company and to record what **really happened** in the meeting: agenda, linked records, attendance and minutes.

**Approval follows three rules of the company:** agenda and attendance, who may approve, and independence. They are on the **Company rules** tab of **Parameters and system definitions**. Until all three are approved, you can only prepare and record. Decisions and commitments are on the **Management decisions and follow-up** page. Both pages show the same record.

## Who uses it
- **DPA:** prepares the review and records the meeting (`governance.review.write`).
- **Regulatory / Assurance and Technical Superintendent:** read the plan and the minutes (`governance.read`).
- **Approver:** decides about the plan and the minutes (`governance.review.approve`) and must also be named in the company rule.
- A separate permission is needed to see and record who was present (`governance.attendance.read`).

## Before you start
- Your access must cover all vessels of the company. An account for one vessel only cannot open this page.
- You can link only documents, inspections, findings, risk assessments and changes that you may already read on their own screens.

## Step by step
1. Press **New review**. Enter the company, the number, the type, the title and the period. Write a reason too when the review is extraordinary.
2. In the plan section, press **Edit draft**. Enter the meeting time, the chair, the participants and the agenda items.
3. Add the required agenda items with the buttons **Required agenda item**. They come from the company rule. Give each agenda item a responsible person, an expected output and the related records. You can leave a field empty when you do not know it.
4. Choose **Submit for review** under the plan and write a reason. Another person chooses **Decide** and records the result.
5. When the meeting starts, press **Start meeting**. Enter the real time, the place and the reason.
6. Record the people and the discussion with **Add attendance** and **Add note**.
7. Press **End meeting** and choose the result.
8. Fill in the minutes and submit them. They open only after a meeting has ended and need an approved plan. Another person decides about them.
9. Close the review when every decision is decided and no commitment is open. **Reopen** starts a new cycle.

## What the states mean
- **Draft:** no meeting is recorded. The review can be cancelled with a reason.
- **Planned:** another person approved the plan.
- **In progress:** at least one meeting is recorded. The review can no longer be cancelled.
- **Cancelled:** the plan was dropped. It can be prepared again; the cancellation stays in the history.
- **Minutes in review:** the minutes wait for the decision of another person.
- **Follow-up:** the minutes are approved and at least one commitment is open.
- **Defined by the company:** shows the rule and its version. The versions are fixed when the first text is submitted.
- **The exact time is not known:** the time was left empty. The system does not fill in the time of recording.

## What you cannot do / caution
- A meeting record cannot be deleted or changed. **Correct** adds a new record and the original stays visible.
- Safety reports, investigations and their actions cannot be linked here and are not counted.
- Linked records outside your access are not shown. You cannot remove an agenda item that contains them.
- You cannot decide about a text that you wrote or submitted in any version. A person who recorded attendance cannot approve the minutes. A person who wrote or submitted any text cannot close the review.
- The rules are defined by the company. They are not an expert approval and not proof of legal compliance.

## If something goes wrong
- **This record changed elsewhere:** press **Reload**, then enter your change again.
- **The time does not fit between the start and the end of the meeting:** check that you entered the time in UTC.
- **You do not have permission:** check your role; contact your tenant administrator if needed.

## Related pages
