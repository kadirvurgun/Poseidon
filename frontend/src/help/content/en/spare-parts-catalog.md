---
key: spare-parts-catalog
title: Spare parts catalog
roles: [Chief Engineer, Technical Superintendent]
permissions: [spare.read]
related: [inventory-stock, critical-spares, supplier-order-tracking]
screenshots: []
reviewed: false
---
## What this page is for
Lists the parts of the spare register with code, number, name, unit, criticality, linked and compatible equipment, manufacturer, limits, hazard, shelf life and preferred supplier. It is not a separate parts database; it is the same register as **Critical spares and requisitions**.

## Who uses it
- **Chief Engineer / Technical Superintendent:** to look up part definitions.

## Before you start
- You need spare read permission (`spare.read`).
- The page opens on the records of every vessel in your scope; narrow it with the **Vessel** column and filter.

## Step by step
1. Double-click a row, or select it and press **View**; the record opens on its own vessel's page.
2. Find the part among the rows of this page with the **Search** box; use **Next** if needed.
3. Press the equipment name to open the equipment card.
4. To change the definition press **Edit in the spare register**.

## What the states mean
- **Limit not configured:** no minimum or maximum quantity is set.
- **Not assessed:** nobody assessed the hazard of the part. It does not mean "not hazardous".
- **Not held in this product:** fields of the source analysis without a record or connected source. They are unknown, not empty or zero.

## What you cannot do / caution
- Price, currency and purchase orders belong to the ERP; they are not entered here. The preferred supplier comes from the approved supplier list of the company.
- The search covers only the 25 rows of the open page.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
