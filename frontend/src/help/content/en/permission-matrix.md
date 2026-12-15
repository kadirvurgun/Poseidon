---
key: permission-matrix
title: Permission matrix and groups
roles: [Tenant Admin]
permissions: [membership.read]
related: [user-admin, system-lookups]
screenshots: []
reviewed: false
---
## What this page is for
It shows the access of each role per module and lets you prepare your company's own roles as drafts. It also shows, read only, the number of active people in each product bundle and where sign-in security (MFA) is managed. Tabs: **Permission matrix**, **User groups**, **Sign-in security (MFA)**.

## Who uses it
- **Tenant administrator:** to review who can reach what.

## Before you start
- Tenant-wide `membership.read` is required. Drafting a role, publishing it and assigning it are separate rights.

## Step by step
1. On **Permission matrix**, open a role to see its level per module. Prepare a company role with **New** and change its draft with **Edit**; another person publishes the draft.
2. On **User groups**, read the active member count of each bundle; the member button of an opened row opens user administration.
3. On **Sign-in security**, read where MFA is managed.

## What the states mean
- **Read / Record / Decide / None:** the highest access of the bundle in the module.
- **Unknown in this product:** people's MFA state does not reach this product; it is not counted as on or off.

## What you cannot do / caution
- System roles come with the product and cannot be changed or deleted. A published role is not deleted either: assignments and the history refer to it. An unpublished draft can be discarded.
- You cannot publish a draft you prepared, or give a role a right you do not hold.
- The MFA policy is managed in the identity provider.

## If something goes wrong
- **You do not have access to this page:** contact your tenant administrator.
- **The data could not be read:** check your connection and try again.

## Related pages
