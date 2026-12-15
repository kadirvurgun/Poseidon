---
key: offline-policy-settings
title: Offline policies
roles: [Tenant Admin]
permissions: [sync.policy.read, sync.policy.draft, sync.policy.approve]
related: [offline-conflict-center, system-health]
screenshots: []
reviewed: false
---
## What this page is for
The offline policies page manages, as a customer setting, which module may work without a connection: module on or off, lease duration, quota and field classification reference. The operator configuration is the upper bound. A customer setting can switch a module off, shorten the lease or lower the quota; it never widens anything. The question it answers: "Which offline modules are on now, and within which limits?"

## Who uses it
- **Tenant administrator:** to review the offline modules and propose a change (proposal right).
- **Second approver:** to approve or reject another person's proposal (approval right).

## Before you start
- Seeing the page needs the offline policy read right. Proposal and approval are separate rights that the customer assigns to roles.
- For every module you switch on, prepare a reference to your company's field classification document.

## Step by step
1. In the table, read each module's operator upper bound, the approved customer setting and the value effective now.
2. Press **Propose a change**. Choose on or off for each module; optionally enter the lease (seconds) and the quota. For the work order module you can untick offline completion requests to block them.
3. Enter the field classification reference for every module that is on (informational: it is recorded with the setting and does not change the operator's field classification), enter the reason for the change and press **Send proposal**.
4. Another authorized person sees the changes against the approved setting, opens the pending proposal on the page, enters a reason for the decision and presses **Approve** or **Reject**.
5. The person who made the proposal can remove it with **Withdraw** before a decision.

## What the states mean
- **Proposed:** not decided yet; it switches on or changes no module.
- **Approved:** the customer setting in force. The effective value is the most restrictive of the operator value and this setting.
- **Superseded, Rejected, Withdrawn:** history records; they have no effect.
- **Offline on (unverified):** the module is configured; this does not mean that data is verified or that a device is ready.
- **No approved setting:** the operator configuration applies as it is.

## What you cannot do / caution
- You cannot approve or reject your own proposal; approval needs another authorized person.
- The lease cannot exceed 86400 seconds (24 hours) and cannot be longer than the operator value.
- An approved change requires a new offline enrollment only for modules whose effective values change. Devices show "offline policy changed" and ask to renew the enrollment; data on devices is not deleted.
- Switching off the certificate lookup copy or the document shelf stops new copies; a copy already on a device stays readable until its own expiry.
- Approving or rejecting needs the approve right; withdrawing needs the propose right.
- This page does not approve or verify records captured offline.

## If something goes wrong
- **Offline policies could not be read:** check the connection and press **Retry**.
- **A proposal is pending:** that proposal must be approved, rejected or withdrawn first.
- **The proposal or the approved setting changed:** reload the page and decide again.

## Related pages
