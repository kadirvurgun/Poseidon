---
key: connector-catalog
title: Connector definitions
roles: [Tenant Admin, Support / Engineering]
permissions: [integration.connector.read, integration.connector.write, integration.connector.approve, integration.run.read, integration.run.start, integration.run.review, integration.run.activate]
related: [integration-mapping, integration-events, integration-hub]
screenshots: []
reviewed: false
---
## What this page is for
Use this page to describe how another system is connected, to put an approved connector into use for a vessel, and to review each run.

Received rows never go straight into the records. A person reviews them, and then completes an import.

## Who uses it
- **Support / Engineering:** writes the definition (`integration.connector.write`) and starts runs (`integration.run.start`).
- **Tenant Admin:** approves the definition (`integration.connector.approve`), puts it into use (`integration.run.activate`) and reviews runs (`integration.run.review`).
- Everyone who uses the runs also needs `integration.run.read`.

## Before you start
- Your access must cover all vessels of the company.
- For an incoming connector, another person must approve a field mapping.
- For an interface, the operator of the installation sets the list of allowed addresses and the secret store entry. A connector with a controlled file needs neither.

## Step by step
1. Press **New connector definition**, then **Edit draft**. Complete the items in the list **Blocking items** and press **Submit for review**.
2. Another person enters a reason and presses **Approve the text**.
3. Under **Put into use**, choose the vessel and the approved field mapping, or the data area for outgoing data. Enter a reason and press **Put into use**.
4. Under **In use for vessels**, choose a file and press **Read the file**, or press **Start a run**. Leave **Check only, save nothing** on for the first run.
5. Open the run. Read the rows that cannot be used and correct them in the other system.
6. Start the run again without **Check only, save nothing**.
7. Another person opens **Runs**, checks the content, enters a reason and presses **Accept** or **Reject**.
8. For incoming content, press **Continue with the import** and complete the import in the same browser session. For an outgoing file, press **Download the file**.

## What the states mean
- **Ready to be put into use:** the text is approved and nothing is missing. No data moves yet.
- **Received, waits for a review** and **Prepared, waits for a review:** a person must decide.
- **Accepted, the import was opened:** the records change only when the import is completed.
- **Waiting for the next attempt:** the server tries again after 1, 5 and 15 minutes.
- **Failed, no more automatic attempts:** correct the cause, then press **Repeat**.
- **Sent, the result is not known:** ask the other system first. The server does not send again without a person.
- **Health** comes only from real runs. **Unknown** means that no run has finished yet.

## What you cannot do / caution
- A person who wrote the definition or the mapping cannot approve it or put it into use. The person who started a run cannot review it. This also holds for a run that repeats an earlier one. A scheduled run is accepted by a person who neither wrote the definition nor put it into use.
- Never write a password, a key or a token in any field. Text that looks like one is refused and not saved.
- A new version does not change a connection in use. End the use and put the new version into use.
- Outgoing data is limited to vessels and equipment. Receiving messages from another system is not available.
- Files marked **FICTIONAL** are only for tests.

## If something goes wrong
- **Something is missing for a run:** the list on this page names each item. The operator sets the address list and the secret store entry.
- **Another run is still open:** open it, then review it or end it.
- **No approved field mapping fits the current target:** open the mapping, save it again and have it approved.
- **This record changed elsewhere:** press **Reload**, then enter your change again.

## Related pages
