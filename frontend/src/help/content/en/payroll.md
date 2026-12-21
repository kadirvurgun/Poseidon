---
key: payroll
title: Monthly pay accounts
roles: [HR, Management]
permissions: [payroll.read, payroll.statement.write, payroll.statement.approve]
related: [wage-scales, payroll-expenses, payroll-allotments, crew-assignments]
screenshots: []
reviewed: false
---
## What this page is for
Prepare the monthly account of one seafarer on one vessel, as MLC 2006 Standard A2.2 asks: the wages due, the amounts paid, additional payments and the exchange rate used. Another person approves it, and the seafarer then sees it in **My profile**.

## Who uses it
- **Person with the statement writing right (`payroll.statement.write`):** prepares the account.
- **Another person with the statement approval right (`payroll.statement.approve`):** approves it.
- Wage data needs `payroll.read`. The finance or HR reading rights alone never show it.

## Before you start
- Have an approved **Wage scale** for the vessel or the company, with a part-month basis.
- The seafarer needs an approved employment contract and a crew assignment with a rank on the vessel.
- Record the exchange rate for any line in another currency (purchasing exchange rates, with source and date).

## Step by step
1. Choose **New**, the vessel, the seafarer, the year and the month.
2. Add overtime, allowances, bonuses, advances and deductions exactly as the company decided them.
3. Tick the approved expense claims to pay back. Active allotments are added by themselves.
4. Save. POSEIDON works out the wages due from the scale, the contracts and the days on board, and shows each line with the rate used.
5. Send it for approval. Another person approves it or returns it with a reason.

## What the states mean
- **Draft:** being prepared; may be incomplete or unknown.
- **Waiting for approval:** sent; the figures are checked again before approval.
- **Approved:** the account of the month; the seafarer sees it and the expense claims in it are marked paid back.
- **Rejected, Withdrawn:** kept for the record.
- **Unknown:** an amount could not be worked out. Each reason is listed; it is never shown as zero.

## What you cannot do / caution
- POSEIDON calculates no tax and no social security contribution. Deductions are applied as entered. It is not a legal payroll ledger.
- Nobody prepares or approves his or her own pay. The approver is compared as a person through HR account links: the approver needs an active approved link, every author an approved link, and no author may be the same person.
- One open or approved account exists per seafarer, vessel and month.
- The current month is not paid in advance: while the seafarer is on board, the days after today are unknown (**the month has not ended**) and the account is sent only after the month or the service period ended.
- An allotment is deducted once a month, whatever number of vessels the seafarer served on: the first open or approved account of the month that carries it keeps it, the others leave it out. If that account is withdrawn or rejected, save the other account again to take the allotment over.
- Withdrawing an approved account releases the expense claims it paid back, so that a later account pays them back.
- An account with an unknown amount, a negative net amount or a changed basis cannot be sent or approved.

## If something goes wrong
- **Unknown amount:** fix the listed reason (approve the scale, set the part-month basis, record the contract, the days on board, the rank or the exchange rate), then save again.
- **The basis changed:** the scale, contracts, days, rates, allotments or claims changed after saving. Open the draft and save it again.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
