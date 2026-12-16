---
key: stock-ledger
title: Stock and movements
roles: [Chief Engineer, Technical Superintendent, Purchasing]
permissions: [stock.read, stock.write]
related: [stock-locations, inventory-stock, critical-spares, purchase-orders]
screenshots: []
reviewed: false
---
## What this page is for
See how much of each item is at each location. The balance is calculated from the recorded movements: receipt, issue, transfer, adjustment and stocktake.

## Who uses it
- **Crew and office staff with the stock right:** record movements and limits.
- **Readers:** view balances and movements.

## Before you start
- The item must be in the part catalog and the location must be active.
- The first movement of an item is usually a stocktake.

## Step by step
1. The list shows every item and location with its balance; filter by vessel or state.
2. Choose **New** and the vessel to record a movement: stocktake, issue, transfer or adjustment.
3. Enter the quantity with a dot for decimals. An adjustment needs a reason.
4. For an issue you can choose the work order it is for.
5. Open a row to see all movements and to set the minimum and maximum of the item at this location.
6. On a vessel you can link a critical spare to the item; then count the item once.

## What the states mean
- **Unknown / Not counted:** no movement was recorded. This is not zero.
- **Below minimum, Within limits, Above maximum:** the balance compared with the limits of this location.
- **No limits set:** there is a balance but no minimum or maximum.

## What you cannot do / caution
- Stock can never go below zero.
- A movement cannot be changed or deleted; record another movement to correct it.
- Linking a critical spare cannot be undone, and its earlier count is not copied. From then on its stock comes only from these movements. Use on a work order that was not issued yet is shown separately and subtracted. After an adjustment, or when only one of several locations was counted, nobody can tell whether the balance already contains that use. Then both figures are shown as **Consumption unresolved**; count every location to clear it.
- Receipts come from a purchase order.

## If something goes wrong
- **Not enough stock:** check the balance and the location, or count the item.
- **The stock changed meanwhile:** refresh the page, check the balance and record again.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
