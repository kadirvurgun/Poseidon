---
key: part-catalog
title: Part catalog
roles: [Tenant Admin, Technical Superintendent]
permissions: [directory.read, directory.write]
related: [vessel-types, spare-parts-catalog]
screenshots: []
reviewed: false
---
## What this page is for
Define your company's part catalog: part code, name, maker, maker part number, counting unit and an optional equipment type. The catalog is tenant-wide, not tied to a vessel. Stock, orders and critical spares are kept per vessel on their own pages.

## Who uses it
- **Tenant administrator / technical superintendent:** adds, edits, deletes or deactivates parts.
- **Other users:** view the list.

## Before you start
- Adding and changing parts needs the tenant-wide directory management right.

## Step by step
1. The list shows every part; use search (code, name, maker, maker part number), the status filter, sorting and export.
2. With **New**, enter a code, a name and a unit; maker, maker part number, equipment type and notes are optional. The code contains capitals, digits, hyphen, dot or underscore and is unique in the tenant.
3. Open a row and use **Edit** to change it.
4. Delete an unused part with **Delete**; deactivate a part that should no longer be used with **Deactivate** and a reason of 3–500 characters.
5. Reopen an inactive part with **Reactivate** on its record page.

## What the states mean
- **Active:** can be used in new records.
- **Inactive:** not offered for new records; existing records keep it. The part is not deleted.

## What you cannot do / caution
- A part in use cannot be deleted; it is deactivated.
- A catalog part is not stock, an order or an approval, and does not state that it fits any equipment.
- Every change is written to the action history.

## If something goes wrong
- **This code is already used:** choose another code.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
