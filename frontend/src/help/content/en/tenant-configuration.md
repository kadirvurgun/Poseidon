---
key: tenant-configuration
title: Parameters and system definitions
roles: [Tenant Admin]
permissions: [config.read, config.resolve, config.draft, config.approve, config.reject]
related: [user-admin, audit, companies]
screenshots: []
reviewed: false
---
## What this page is for
This page answers two questions: "Which fields are configurable?" and "Where are the system definitions?" All 354 definitions of the source set are listed with their owner document, kind, risk, scope and status (54.01 §6). You can propose a new value for implemented definitions that take one; another person decides. Definitions that are not implemented yet are also shown, but they cannot be edited.

## Who uses it
- **Tenant administrator:** reviews parameters and proposes values.
- **A second person with decision rights:** approves or rejects the proposal. The proposer can never decide their own proposal.
- Users with read access only see the list and the history.

## Before you start
- The page needs tenant-wide read scope and parameter read permission. Seeing effective values, proposing, approving and rejecting are separate permissions.
- Proposals and decisions need tenant-wide manage scope.
- For a policy reference, have the owner's record, revision and SHA-256 details ready.
- A live server connection is required; nothing can be changed offline.

## Step by step
1. In the **Parameter list** tab search by key; filter by **Owner**, **Risk**, **Kind** and **Status**, then press **Apply**.
2. Open a key. Read the source document, the allowed range and what happens when no value exists.
3. Under **Find the effective value** enter the scope and, if asked, the selector. To see a past situation tick **As of a past moment**; the effective moment and the known moment are entered separately.
4. To change a value press **Propose a value**. Enter scope, selector, new value, validity dates and reason.
5. Press **Check** and compare the effective value with the new value. Then use **Send for decision**.
6. The second person opens the record in **Proposals and decisions**, writes a reason and presses **Approve** or **Reject**.
7. See approved values with a future start in the **Scheduled values** tab.
8. To return to an earlier value press **Propose this value again** in the **History** of the record. This is a new proposal and needs a new decision.
9. The **System definitions** tab counts definitions by owner document. The **Usage health** tab shows which definitions have a registered owner check.

10. Use the **Company rules** tab for rules that the sources leave to the company: impact method, arrival checklist, voyage closing, three rules for management reviews, the cargo rule set, the rule for closing a tug job, the methods for safety culture and customer value, the rule for using the assistant, and the texts for confidential reports. Press **Enter a new version**, name the basis and fill in the questions.
11. Another person writes a reason and presses **Approve as company rule**. The steps that need this rule then open. Records keep the version they were made with.
12. The **Port list** and the **Supplier list** are entered on the same tab: press **Add entry** and write a code and a name (at most 500). Records can choose an entry only after the approval. Keep a code when only the name changes. The **Drill intervals** rule holds one number of days for each emergency. Without an approved rule the emergency screen shows no date for the next drill.
13. For cyber work, enter the severity scale, the response method, the rule for restoring and closing, and the list of required controls with the recovery targets. For crew changes, enter the handover rule; without **Travel and visa** among the open points that may be accepted no plan can be approved, because the product has no travel or visa source. Mark a source only if the approver may accept that it stays unknown. For the coverage of certificates and evidence, enter the two lists of required records.

## What the states mean
- **Implemented:** the definition is registered in the product. It does not mean that an effective value exists.
- **Managed on its owner page:** the value is edited on another page; use the link.
- **Not implemented yet:** the source document defines it, but no product feature reads it. It has no value.
- **Not configured:** no approved value exists for this scope. It does not mean zero or ready.
- **Ambiguous / Blocked / Unknown:** the value could not be determined safely; the reason is listed below it.
- **Waiting for a decision / Approved / Rejected:** the state of the proposal. An approved value is not yet activated; the page says so separately.
- **Scheduled / Expired / Historical:** values with a future start, values past their end and values that are no longer selected.

## What you cannot do / caution
- You cannot add a definition or change its range or scope.
- You cannot approve or reject your own proposal. Only one proposal can wait for the same scope.
- Records are never deleted or changed. A past value gives no permission today.
- Approval gives nobody authority over ship or tug operations.
- Impact analysis, multiple approval, schedule cancellation, activation and usage reports do not exist yet. The page shows them as unknown or not configured.
- Fictional sample proposals can never be approved. Fictional example company rules can be approved for a test; replace them before real use.
- Nobody can approve a company rule version that they worked on. An approved version cannot be changed; enter a new one. This includes earlier and withdrawn versions of the same rule.
- A company rule is not an expert approval and not proof of legal compliance.

## If something goes wrong
- **A proposal for the same scope is already waiting:** open the record and have it decided first.
- **The record changed meanwhile:** press **Reload current state** and make your change again.
- **Outside the allowed range:** check the range of the definition; it cannot be changed here.
- **The outcome is unknown:** **Retry** sends the same request and does not create a second proposal.
- **You proposed this value:** ask another person with decision rights.
- **You are not authorized to view parameters:** ask the person who manages **Users and permissions**.

## Related pages
