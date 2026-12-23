---
key: crew-hr-dashboard
title: HR manager dashboard
roles: [Shore Operations]
permissions: [hr.dashboard.read]
related: [people-workspace, training-plan, crew-qualification-review, crew-assignments]
screenshots: []
reviewed: false
---
## What this page is for
Shows, worked out on the server, headcount by company and vessel, expiring contracts and certificates, pending leave, overdue training and open qualification reviews.

## Who uses it
- **HR manager:** reads the dashboard (`hr.dashboard.read`); each indicator also needs the read right of its own source.

## Before you start
- The window is 60 days; counts are worked out for today's date.

## Step by step
1. Open the dashboard.
2. Go to the detail screen of an indicator with **Open source screen**.
3. Check the headcount in the company and vessel tables.

## What the states mean
- **Number:** the source could be read and counted.
- **Not permitted (no data):** you may not read this source; it does not mean zero.
- **Not configured (no data):** the source rule (e.g. the crew assignment rule) is not defined.

## What you cannot do / caution
- The dashboard makes no decision or approval; it only shows counts.
- Certificates without an expiry date are not counted as "not expiring"; they are shown on their own.

## If something goes wrong
- **No access:** ask your administrator for the `hr.dashboard.read` right.

## Related pages
