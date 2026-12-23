---
key: customer-value
title: Measured value
roles: [Product Owner, Tenant Admin]
permissions: [value.dashboard.read, pilot.program.read]
related: [pilot-mode, pilot-program, pilot-gate, production-readiness]
screenshots: []
reviewed: false
---
## What this page is for
It compares a starting value with a later value that was measured in the same way. It also shows the pilot records. There is no separate page for packages and prices; the address `commercial-packages` opens this page too.

## Who uses it
- **Product Owner, Tenant Admin:** record measurements, confirm them and read the comparison.

## Before you start
- You need the permission to read measured value or pilot programmes. Recording and confirming are two more permissions.
- A company method must be approved on the **Company rules** tab of **Parameters and system definitions**. It says which measures are used, how long a period is and how many cases are needed.

## Step by step
1. Choose a measure. Read its definition.
2. Enter the starting value for a finished period: the numbers that were counted or the single times, and where they come from.
3. Another person checks the numbers and confirms or rejects them.
4. Later enter and confirm the later value in the same way.
5. Read the comparison.
6. If a confirmed value was wrong, open **Replace this value** under it, enter the right numbers and the reason. Another person has to confirm them.

## What the states mean
- **Comparable:** both sides are confirmed, use the same method and number of tasks, and have enough cases.
- **Not comparable:** the method, the number of tasks or the order of the periods is different.
- **Not measured yet:** one side is missing. A missing value is not zero.
- **Too few cases:** the difference is not shown.

## What you cannot do / caution
- The page shows and estimates no saving, return on investment, price or customer name.
- A difference does not prove that the product is the cause.
- You cannot confirm your own numbers.
- There is one confirmed starting value for a measure and an operation mode, and one later value for each period. A second one is possible only as a replacement; the comparison then shows the old value and the reason.
- Do not write names of people.

## If something goes wrong
- **The data could not be read:** check your connection and press **Retry**.
- **The page does not open:** ask your tenant administrator about your permission (13.03 §10).

## Related pages
