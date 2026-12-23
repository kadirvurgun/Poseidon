---
key: identity-admin
title: Identity administration
roles: [Tenant Admin]
permissions: [identity.account.read, identity.account.manage, identity.group.manage, identity.title.manage, identity.policy.manage, identity.policy.approve, identity.provider.manage]
related: [user-admin, permission-matrix, platform-admin]
screenshots: []
reviewed: false
---
## What this page is for
Identity administration manages POSEIDON's own identity system: user sign-ins, user groups, job titles, the identity policy (password strength, lockout, two-step verification, session length, viewing as another user) and the Google, Microsoft, OIDC or LDAP sign-in providers.

## Who uses it
- **Tenant administrator:** manages sign-ins, groups and providers.
- **Policy approver:** approves or rejects a policy draft prepared by another administrator.
- **System administrator:** when the policy turns on **Don't send the system administrator's configuration changes for approval**, approves their own role, identity policy, company rule and definition drafts.

## Before you start
- Each tab needs its own permission; a tab you may not use says so.
- Membership and role grants are managed on **Users and permissions**; role definitions on the **Permission matrix**.

## Step by step
1. From **Users**, open **Users and permissions**; an opened member shows sign-in status, sessions, profile, access by source and linked accounts.
2. On **Groups**, create a group and add members, roles and permissions. The permission picker searches; decision authority cannot be given through groups. An opened row is read-only; use **Edit**, **Retire** or **Delete** to act on it.
3. On **Job titles**, define your organisation's titles with **New**.
4. On **Identity policy**, change the settings and save them as a draft with a reason. Another authorised person approves the draft.
5. On **Sign-in providers**, add a provider, register the shown redirect address with the provider and use **Test** to try the connection.

## What the states mean
- **Default / Approved policy:** where the effective policy comes from.
- **Draft:** a change that is not effective yet and waits for approval.
- **Secret stored:** a client secret is kept; its value is never shown again.

## What you cannot do / caution
- You cannot approve a policy draft you prepared yourself (four-eyes principle). The one exception is a person with the System administrator profile when the policy explicitly allows it; such a self-approval is recorded separately. The setting is off by default and never covers ship/tug safety decisions, permits, human sign-offs or expert verdicts.
- You cannot give a group a permission you do not hold, or raise your own access through a group.
- A record in use cannot be deleted: a title an account carries, a group with members, roles or permissions, and a sign-in provider with linked accounts. Deactivate it instead.
- Viewing as another user is off by default; when on it needs a reason and a time limit, is read-only and is recorded.

## If something goes wrong
- **The record changed meanwhile:** load the current state and try again.
- **The provider test failed:** check the address, client id and secret and the redirect address.
- **E-mail delivery is not configured:** sign-in invitations and reset links cannot be sent; contact the system administrator.

## Related pages
