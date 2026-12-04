---
key: supplier-order-tracking
title: Supplier and order tracking
roles: [Chief Engineer, Technical Superintendent]
permissions: [spare.read]
related: [critical-spares, inventory-stock, spare-parts-catalog]
screenshots: []
reviewed: false
---
## What this page is for
Shows technical requisitions and the ERP export reference of approved requisitions. Purchase orders belong only to the ERP system. Because no ERP order source is connected, the order status stays unknown.

## Who uses it
- **Technical Superintendent / Chief Engineer:** to follow the reference of an approved requisition with the ERP team.

## Before you start
- You need spare read permission (`spare.read`).
- Choose a vessel first. Without a vessel the page only shows the vessel list.

## Step by step
1. Choose the vessel from the list.
2. Read the requisition state and the approved quantity.
3. Give the **ERP export reference** to the ERP team.
4. Press **Open source record** to open the requisition.

## What the states mean
- **Approved for ERP export:** the human approval is recorded; it does not mean that an order was placed.
- **Order status: Unknown:** no ERP order source is connected.
- **Not ordered from here:** the requisition is not approved or was rejected.
- **Not held in this product:** fields of the source analysis without a record or connected source. They are unknown, not empty or zero.

## What you cannot do / caution
- No order, supplier, price or receipt data is entered.
- No delivery date is estimated.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
