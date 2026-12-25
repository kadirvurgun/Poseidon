---
key: due-notices
title: Due date reminders
roles: [Tenant Admin, Shore Operations]
permissions: [config.read, config.draft, config.approve]
related: [certificate-command-center, crew-competence, emergency-readiness, training-plan, management-of-change, account]
screenshots: []
reviewed: false
---
## What this page is for
Decide who is told, how many days before, and how, when a vessel certificate, a crew certificate, a drill, a planned training or a temporary change falls due. POSEIDON checks the records by itself and tells every person once for each rule step.

## Who uses it
- **Company administrator:** writes the rules and looks at the delivery status.
- **A second person with the approval right:** approves or withdraws a rule.
- **Every signed-in person:** chooses the channels of their own reminders under **My account > Reminders**.

## Before you start
- Seeing rules needs the right to read company settings; writing and approving are two separate rights.
- The person who wrote a version cannot approve it.
- E-mail works only when the operator has set up a mail server. The page says so when it is missing.

## Step by step
1. Select **New** and enter a name and what falls due.
2. Enter the days before the due date, for example 90, 60, 30. The button fills in the suggestion; your company decides the numbers.
3. Choose who is told. If the reminder has to reach somebody else later, also choose the next role and the number of days.
4. Choose the channels and answer whether the reminder is mandatory and whether the rule is in use after approval. Save the draft.
5. Another person opens the draft, writes a reason and selects **Approve**.
6. To change an approved rule, select **Edit**. A new draft opens; the approved version works on until the draft is approved.
7. Select **Delivery status** to see every reminder that was raised and what became of it. Filter by vessel, by what falls due or by status.

## What the states mean
- **Draft:** sends nothing. The record names what is still missing.
- **Approved:** the rule is checked regularly. "Switched off" means that the company approved a version that sends nothing.
- **Withdrawn:** sends nothing more.
- **No due date: needs review:** the record has no date. It is not in order; somebody has to look at it.
- **Nobody could be told:** no person in the chosen role may read the record. The reminder goes out as soon as somebody may.
- **Not sent: e-mail not set up:** the message did not leave this server.
- **In the notice inbox:** the reminder is in the in-app notices of the person.
- **Accepted by the mail server:** the mail server took the message. It does not prove that it arrived or that somebody read it.
- **Record cannot be read:** the stored text of the record is damaged; its date is unknown and somebody has to look at it.
- **Withheld:** you may see that there was a reminder, but you may not read the record itself.

## What you cannot do / caution
- A reminder does not extend, renew or approve anything.
- A person without access to the record gets no reminder. The message names only the kind of record, the vessel, the date and a link.
- A mandatory reminder cannot be switched off in the app.
- A new due date, for example after a renewal, starts the reminders again.
- **Company escalation rules (Definitions › Notification escalation rules):** when no rule of a record has a next role, an in-force company escalation rule for that kind (or for any kind) passes the reminder on once per record and due date to its role or person, after its waiting time and only while nobody opened the reminder (an overdue or undated record is passed on even if it was opened). Only people who may read the record are told; otherwise the delivery status shows **Nobody could be told · passed on by company rule** until the target may read it. A mandatory or overdue reminder counts as critical, every other one as warning.
- The next role is told once per record and due date. The days count from the day the reminder was raised, also when the first role is empty or its people switched the reminder off. The first reminder that really reaches somebody starts them once more; later reminders do not.
- Days are counted in the time zone of the approved company calendar, or in UTC without one. The page says which of them applies.

## If something goes wrong
- **Approve is closed:** read the line above the button; something is missing or you wrote this version.
- **Nobody receives e-mail:** check the note about e-mail on this page and the delivery status. A person also needs a confirmed e-mail address.
- **Someone else changed the rule:** reload the page and try again.

## Related pages
