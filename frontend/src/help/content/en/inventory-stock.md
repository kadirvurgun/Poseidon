---
key: inventory-stock
title: Inventory and stock
roles: [Chief Engineer, Technical Superintendent]
permissions: [spare.read]
related: [spare-parts-catalog, critical-spares, supplier-order-tracking]
screenshots: []
reviewed: false
---
## What this page is for
Shows the last declared count of the spares, the use recorded since the count, the projected quantity and the stock state. There is no second stock ledger; the data is read from the spare register.

## Who uses it
- **Chief Engineer / Technical Superintendent:** to see low stock and uncounted parts.

## Before you start
- You need spare read permission (`spare.read`).
- The page opens on the records of every vessel in your scope; narrow it with the **Vessel** column and filter.

## Step by step
1. Double-click a row, or select it and press **View**; the record opens on its own vessel's page.
2. Read the **Stock state** column.
3. Compare the last count date with the quantity used since the count.
4. For a new count press **Edit in the spare register**.

## What the states mean
- **Stock unknown:** no count is declared. It is not zero stock.
- **Low stock:** the projected quantity is at or below the minimum.
- **Above minimum (declared):** based on a declared count; it is not audited stock.
- **Short of minimum:** the quantity missing up to the minimum. **Unknown** when there is no count or no minimum.
- **Variance:** the counted quantity minus the quantity expected at that moment. The first count has no variance.
- **Not held in this product:** fields of the source analysis without a record or connected source. They are unknown, not empty or zero.

## What you cannot do / caution
- No count, receipt or issue is recorded on this page.
- Reserved and available quantity belong to the ERP. Batch and expiry show only what a person read on the part at the last count.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
