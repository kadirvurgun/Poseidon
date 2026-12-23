---
key: user-admin
title: Users and permissions
roles: [Tenant Admin]
permissions: [membership.read, membership.manage]
related: [audit, companies, fleet]
screenshots: [1, 2, 7]
reviewed: false
---
## What this page is for
The Users and permissions page manages the **memberships** in your workspace. It answers: "What can this person see and do, and on which vessels?" POSEIDON has its own sign-in: the person chooses the password when accepting the invitation, and the password and two-step rules are set under **Identity administration**. This page **invites** a person to a membership and grants role bundles, permissions and vessel scope (13.03 §9). A new member is invited: the invitation grants nothing until the person accepts it.

## Who uses it
- **Tenant administrator:** assigns user, role, vessel and object scope with least privilege, invites new members and manages delegations and suspension (13.03 §9).
- **System administrator:** the built-in profile holding every product permission (role bundle **System administrator**). Only someone who holds all of its permissions can grant it; the first one is set up at installation. Pilot/UAT gates and expert verdicts are not part of it, and appointments and four-eyes rules still apply. Use **Tenant administrator** when least privilege is needed.
- Other users with membership read access can view the list but not change it.
- The **invited person** only opens the invitation link; they never see this page.

## Before you start
- Viewing needs membership read; changing needs membership manage plus tenant-wide manage. With read access only you see "You can view but not change memberships."
- The person needs no account beforehand. Whoever holds the invitation link can accept it and chooses the sign-in e-mail and password there.
- Plan a trusted channel to hand over the invitation link (for example your organisation's own messaging). If your system administrator has set up e-mail, you can enter an address in the form and POSEIDON sends the link there.
- You can grant only permissions you hold yourself. Another administrator edits your own membership.
- Membership administration needs a live server connection; nothing can be changed offline.

## Step by step
1. See members in the **Members** list. Filter by **Status** (for example **Invited**) and **Role bundle**, then press **Apply**. To search, enter the start of the membership or account id and press **Search**.
2. Open a member by selecting its row. Review **Effective permissions**, **Vessel scope**, **Invitation**, **Grant history** and **Delegations**.
3. To invite a member press **New** above the list. Choose at least one **Role bundle**, add **Individual permissions** if needed and set the scope (tenant-wide or at least one vessel). Each vessel has one row: choose the vessel, then **Can edit** if the person may change its records. Then press **Create membership**.
4. The member opens as **Invited** with the **Invitation link**. Press **Copy invitation link** and hand the link over. The link is shown only now; it works once and expires after 24 hours.
5. If the link was lost or expired, press **Create a new invitation link**; the previous link stops working. To withdraw the invitation press **Revoke invitation**.
6. The invited person opens the link, checks what the invitation grants, chooses a password and presses **Accept invitation**. They then work with the grant you set; the member then shows **Active** and **Invitation accepted**.
7. To change an existing member's grant press **Edit grant**, then **Save grant**. Each save creates a new grant revision; older revisions stay in **Grant history**.
8. For a temporary hand-over use **Delegate from this member** and fill in the delegate, **Valid from**, **Valid until**, **Reason** and **Delegated permissions**.
9. To stop access use **Suspend** in **Lifecycle**; **Resume** reopens it. **Revoke membership** is final.

## What the states mean
- **Invited:** the membership waits for the invited person. It grants nothing and reserves the account nowhere, also not in any other organisation.
- **Invitation pending / Invitation expired / Invitation replaced / Invitation revoked / Invitation accepted:** the state of the latest invitation link. An expired, replaced or revoked link can never be accepted.
- **Active / Suspended / Revoked:** the membership lifecycle. A suspended or revoked member's next request is denied.
- **Grant source — Managed here:** the grant was given on this page and can be changed here.
- **Grant source — Operator configuration:** the grant comes from the server configuration (bootstrap/break-glass) and cannot be edited here.
- **Grant source — No grant:** a record exists but grants nothing.
- **Not held by you / You do not hold every permission of this bundle:** you cannot grant this permission or bundle because you do not hold it.
- **Saved. The change takes effect on the member's next request.** An invited member's access starts at the next login after accepting.

## What you cannot do / caution
- You cannot grant a permission, vessel or tenant-wide access you do not hold.
- You cannot change your own membership; the last active administrator cannot be removed.
- A membership is not deleted; it is suspended or revoked. Records, approvals and the action history keep naming the person.
- An account can hold an accepted membership in one organisation only. An invitation never moves an account that already belongs elsewhere; the invited person then sees only that the invitation cannot be accepted.
- Treat the invitation link like a key: anyone who holds it can accept it. Do not post it in shared channels. Always pass on the whole link: the secret part after **#** is read only by the browser and never reaches the server or its logs.
- Decision, verification and approval permissions are never in a bundle. Only an administrator who holds them can grant them, one by one. An invited person can use them after accepting the invitation personally. An account without an accepted invitation, or with a second entry in the operator configuration, cannot decide. Appointment-gated actions (for example tug or departure decisions) also need an operator appointment. Granting a role bundle does not appoint anyone as Master or verifier.
- You cannot approve a delegation where you are source or delegate. A delegation never exceeds the source's current authority and is never tenant-wide.
- POSEIDON stores passwords only as protected hashes and keeps only a fingerprint of the invitation link; nobody can read either.

## If something goes wrong
- **This identity is configured by the operator, already a member here or already invited here.** Open the existing member instead, or revoke the old invitation first.
- **The invited person sees "This invitation cannot be accepted":** the link expired, was used, replaced or revoked, belongs to another account, or their account already belongs to an organisation. Check the **Invitation** state and press **Create a new invitation link** if needed.
- **The link was not copied:** select the link field and copy it manually.
- **Exceeds your own authority:** choose a narrower bundle or scope, or ask an administrator who holds the permission.
- **The record changed meanwhile:** press **Reload current state** and make your change again.
- **The outcome is unknown. Retry with the same request or reload.** You can safely resend the same command.

## Related pages
