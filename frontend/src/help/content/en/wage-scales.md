---
key: wage-scales
title: Wage scales
roles: [HR, Management]
permissions: [payroll.read, payroll.scale.write, payroll.scale.approve]
related: [payroll, position-definitions]
screenshots: []
reviewed: false
---
## What this page is for
Record the monthly amounts per rank and pay component for one vessel or for the company, and how a month with fewer days on board is counted. Monthly pay accounts are worked out from the approved version.

## Who uses it
- **Person with the scale writing right (`payroll.scale.write`):** prepares a version.
- **Another person with the scale approval right (`payroll.scale.approve`):** approves it.

## Before you start
- Decide the figures inside the company (collective agreement, employment agreements). POSEIDON proposes no figure and no minimum wage.
- Use the rank codes of the crew positions so that the days on board find their wage.

## Step by step
1. Choose **New** and the vessel, or the company for all vessels without their own scale.
2. Enter the title, the currency and the part-month basis:
   - **Calendar days:** each day on board is one day of its month (October 1/31, February 1/28).
   - **Thirty days (30/360):** every month counts 30 units whatever its length. Days 1 to 29 earn one unit each; in a 31-day month day 30 earns one unit and day 31 none; in a shorter month the last day earns the units left to 30 (28 February three, 29 February in a leap year two). A whole month on board pays exactly the monthly amount, however it is split between contracts or ranks.
   - Each part of a split month is rounded so that the parts add up exactly to the monthly amount.
3. Add a line per rank and pay component. Every rank needs a basic wage.
4. Save, then send it for approval. Another person approves it.
5. To change an approved scale choose **New version**. The old version is replaced when the new one is approved; accounts already made keep the version they used.

## What the states mean
- **Draft, Waiting for approval:** not yet in force.
- **Approved:** in force for the vessel or the company.
- **Replaced, Rejected, Withdrawn:** kept for the record.

## What you cannot do / caution
- A scale is sent for approval only with a part-month basis and a basic wage for every rank.
- The person who wrote a version cannot approve it. Persons are compared through HR account links.
- The fictional demo scale cannot be sent or approved until someone saves the company's own figures.
- Amounts must fit the minor unit of the currency.

## If something goes wrong
- **There is already an open or approved scale:** open it and choose **New version**.
- **Too many decimals:** use the decimals of the currency (for example none for JPY).
- **Someone else changed the record:** refresh the page and try again.

## Related pages
