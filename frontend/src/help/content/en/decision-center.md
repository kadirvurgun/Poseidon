---
key: decision-center
title: Decision center
roles: [Master, Tug Master, DPA, Technical Superintendent]
permissions: [directory.read]
related: [command-center, departure-signoff, tug-readiness, risk-assessment]
screenshots: []
reviewed: false
---
## What this page is for
This page puts two things side by side: work that waits for a human decision, and decisions that are already recorded. **You cannot decide here; each decision is made on its own screen.**

## Who uses it
- **Master and Tug Master:** to find decisions that wait on the vessel.
- **DPA and Technical Superintendent:** to see waiting approvals and the latest decisions of the vessels.

## Before you start
- You need directory read permission (`directory.read`) and the read permission of at least one main list of this page.
- The page shows only records that you may already read in the module that owns them.

## Step by step
1. Open the page. Choose a vessel, or leave the list on all vessels.
2. Start with the first row of **Work queue**.
3. Under the queue, open the group of the work, for example **Operations**.
4. In a decision list, read the reason under the status before you use the decision.
5. Press the name of a record to open the screen that owns it, and do the work there.
6. Come back to the page and press **Refresh**.

## What the states mean
- **Waits for a decision or approval:** nobody has recorded a decision yet.
- **Recorded information:** a person recorded the decision. It never enters the work queue.
- **Current validity is not checked here; open the record:** the decision may no longer be valid.
- **The source of this information is not configured:** the product has no record for this information. The state is unknown.

## What you cannot do / caution
- With several vessels, each decision list shows only the latest decision of each vessel. Workflow tasks and AI suggestions are not configured in this product.
- The page only reads. It changes no record and gives no authority.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
