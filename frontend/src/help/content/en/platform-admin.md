---
key: platform-admin
title: Tenant and platform administration
roles: [Platform Operator]
permissions: [platform.tenant.read, platform.tenant.manage]
related: [identity-admin]
screenshots: []
reviewed: false
---
## What this page is for
This page decides how this POSEIDON installation works: **multi-tenant (SaaS)** or **single-tenant (on-premises)**. It also manages the default tenant and the list of tenants.

## Who uses it
- Only the platform operator (the team running the installation).

## Before you start
- In multi-tenant mode users enter their organisation code on the sign-in page; tenant administration is available.
- In single-tenant mode the organisation field is hidden and a second tenant cannot be created.

## Step by step
1. Read the current mode and its explanation.
2. To change the mode, choose the new mode and confirm. Switching to single-tenant is possible only while exactly one tenant is active.
3. Choose the default tenant and save.
4. In multi-tenant mode use **New** in the tenant list to create a tenant with a code and a name; open a tenant and press **Edit** to change its name or state.

## What the states mean
- **Multi-tenant (SaaS):** several organisations use the same installation, isolated from each other.
- **Single-tenant (on-premises):** the installation belongs to one organisation.

## What you cannot do / caution
- A tenant is not deleted on this page; its data follows a separate retention and disposal process. Deactivate a tenant that is no longer used.
- You cannot switch to single-tenant while more than one tenant exists.
- Tenant isolation is enforced by the server in both modes.

## If something goes wrong
- **A tenant cannot be created in single-tenant mode:** switch to multi-tenant mode first.
- **More than one tenant exists:** deactivate the extra tenants before switching to single-tenant.

## Related pages
