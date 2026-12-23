---
key: vessel-types
title: Vessel types
roles: [Tenant Admin, Shore Operations]
permissions: [directory.read, directory.write]
related: [vessel-registry, fleet-groups]
screenshots: []
reviewed: false
---
## What this page is for
Your company's catalog of ship and tug types (for example bulk carrier, tanker, ASD tug). The type is a filter in the vessel list and a breakdown in reports. The type in the regulatory profile is kept separately with its source and never changes from here.

## Who uses it
- **Tenant administrator:** adds, edits, deletes or retires types.
- **Other users:** view the list.

## Before you start
- Adding a type needs tenant-wide directory management.

## Step by step
1. The list shows every type; search, the kind and status filters and sorting are available.
2. Use **New** and enter a code, a name and the kind (ship/tug). The code holds capitals, digits, hyphen, dot or underscore.
3. To give a vessel a type, open the vessel on **Vessels and tugs** and choose the type under **Classification**. Only types of the vessel's kind are listed.
4. **Show the vessels using this record** on the record page filters the vessel list by this type.

## What the states mean
- **Active:** can be assigned to vessels.
- **Retired:** cannot be newly assigned; existing assignments stay.

## What you cannot do / caution
- A type a vessel uses cannot be deleted; retire it instead.
- The kind (ship/tug) cannot change after creation.

## If something goes wrong
- **This code is already used:** choose another code.
- **Someone else changed this record:** refresh and try again.

## Related pages
