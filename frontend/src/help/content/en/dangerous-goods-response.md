---
key: dangerous-goods-response
title: Dangerous goods response
roles: [Master, Shore Operations, DPA / HSEQ]
permissions: [emergency.dangerous_goods_response.read, cargo.case.read]
related: [imdg-control, emergency-readiness, safety-events, document-compare]
screenshots: []
reviewed: false
---
## What this page is for
This page shows the **recorded emergency papers** of the open cargo files in one place: EmS reference, MFAG reference, safety data sheet, response plan. It produces no response advice.

## Who uses it
- **Master and ship officers:** to find the recorded papers quickly in an emergency.
- **DPA and shore operations:** to look at the same papers as the ship.

## Before you start
- You need `emergency.dangerous_goods_response.read` and `cargo.case.read`.
- The cargo details need `cargo.detail.read`, the stowage needs `cargo.logistics.read`, and links to documents need `file.read`. A part you may not see is marked as not open to you, never as empty.
- The page does not work offline. Keep printed copies on board.

## Step by step
1. In a real emergency, first follow the procedures of the ship and the EmS and MFAG copies on board.
2. Open the page and choose the ship.
3. Open a cargo file. You see the declared cargo, its stowage and its papers.
4. Look at **Papers that are not recorded**, and look for those papers in the printed copies on board.
5. Open a document under **Recorded documents of the ship**.

## What the states mean
- **Not recorded:** nobody wrote this paper in the file. It does not mean that the paper does not exist.
- **Unknown:** the file is not fully reviewed yet.
- **Ready:** the file meets the cargo rule set of the company. It says nothing about an emergency.
- **Not ready:** a review in the file ended with a negative result.

## What you cannot do / caution
- The product holds no EmS and MFAG texts; the page only shows references that people wrote.
- Nothing is written or corrected here; the file is edited on its own page.
- The list may be incomplete. It does not show that there are no other dangerous goods on board.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You may not see the cargo details:** this does not mean that there are none; contact your tenant administrator (13.03 §10).

## Related pages
