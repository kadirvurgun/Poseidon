---
key: mobile-operations
title: Mobile operations
roles: [Crew, Tug Master, Master, Chief Engineer]
permissions: [directory.read]
related: [offline-conflict-center, today, crew-dashboard]
screenshots: []
reviewed: false
---
## What this page is for
This page shows **only your own** offline work as the server knows it: conflicts that wait for your answer, and offline permissions that have not expired.

## Who uses it
- **Crew, Tug Master, Master and Chief Engineer:** to check offline work before and after a period without a connection.

## Before you start
- You need the read permission of at least one module that can work offline, for example crew, tug, daily records, work orders or certificates.
- The page shows only records that you may already read in the module that owns them.

## Step by step
1. Open the page. It needs no vessel selection.
2. In **Your open sync conflicts**, open each conflict and answer it on the conflict screen.
3. In **Your offline permissions that have not expired**, check the due date; the permission ends on that day.
4. Press the name of a record to open the screen that owns it, and do the work there.
5. Come back to the page and press **Refresh**.

## What the states mean
- **Open:** your offline record and the server record differ, and you have not answered yet.
- **Not expired:** the server permission is still valid.
- **Waiting:** the device has not completed the key step for this permission.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.

## What you cannot do / caution
- The server cannot see the data that still waits on your device. An empty conflict list does not prove that everything was sent.
- The page only reads. It changes no record and gives no authority.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
