---
key: equipment-types
title: Equipment types
roles: [Tenant Admin, Shore Operations]
permissions: [directory.read, directory.write]
related: [technical-workspace, part-catalog, pms-command-center]
screenshots: []
reviewed: false
---
## What this page is for
Define your company's equipment type catalog: code, name and, if you use them, a category and a description (for example main engine, generator, pump, crane, towing winch). The catalog is tenant-wide, not tied to a vessel. Equipment records in the equipment hierarchy and parts in the part catalog choose their type from this list.

## Who uses it
- **Tenant administrator / technical superintendent:** adds, edits, deletes or deactivates equipment types.
- **Other users:** view the list; equipment editors choose a type in the equipment form.

## Before you start
- Adding and changing equipment types needs the tenant-wide directory management right.
- Decide your own codes; the product ships no class-approved equipment list.

## Step by step
1. The list shows every equipment type; use search (code, name, category), the status filter, sorting and export.
2. With **New**, enter a code and a name; category and description are optional. The code contains capitals, digits, hyphen, dot or underscore, is unique in the tenant and cannot be changed later.
3. Open a row and use **Edit** to change the name, category or description.
4. Delete an unused equipment type with **Delete**; deactivate a type that should no longer be chosen with **Deactivate** and a reason of 3–500 characters.
5. Reopen an inactive equipment type with **Reactivate** on its record page.
6. In the equipment form, choose the type from the **Equipment type** list. Only active types are offered; a record keeps a type that was deactivated later.

## What the states mean
- **Active:** the equipment type can be chosen for equipment.
- **Inactive:** the equipment type is not deleted; equipment that uses it keeps it, but it is not offered for a new choice.
- **In use:** at least one equipment record or catalog part uses the type (also by an unlinked text equal to its code or name). It cannot be deleted.
- **Review required:** an equipment record carries a free-text type from before the catalog that did not match exactly one catalog type. A person must choose the catalog type; nothing is guessed.

## What you cannot do / caution
- An equipment type in use cannot be deleted; deactivate it instead.
- The code cannot be changed after the type is created.
- An equipment type is your company's vocabulary, not a class-approved equipment list or maker catalog, and says nothing about whether equipment is fit for service.
- Every change is written to the action history.

## If something goes wrong
- **This code is already used:** choose another code.
- **This equipment type is in use and cannot be deleted:** deactivate it instead.
- **The equipment type is inactive; choose an active one:** in the equipment form choose an active type, or reactivate the type here.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
