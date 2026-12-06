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
It shows, read only, the access of the role bundles per module, the number of active people in each bundle and where sign-in security (MFA) is managed. Tabs: **Permission matrix**, **User groups**, **Sign-in security (MFA)**.

## Who uses it
- **Tenant administrator:** to review who can reach what.

## Before you start
- Tenant-wide `membership.read` is required.

## Step by step
1. On **Permission matrix**, select a cell to see the kinds of rights of that bundle in the module.
2. On **User groups**, read the active member count of each bundle; the bundle name opens user administration.
3. On **Sign-in security**, read where MFA is managed.

## What the states mean
- **Read / Record / Decide / None:** the highest access of the bundle in the module.
- **Unknown in this product:** people's MFA state does not reach this product; it is not counted as on or off.

## What you cannot do / caution
- This page grants no right and creates no group; bundles are given in user administration.
- The MFA policy is managed in the identity provider.

## If something goes wrong
- **You do not have access to this page:** contact your tenant administrator.
- **The data could not be read:** check your connection and try again.

## Related pages
