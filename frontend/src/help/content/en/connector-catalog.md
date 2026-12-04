---
key: connector-catalog
title: Connector definitions
roles: [Tenant Admin, Support / Engineering]
permissions: [integration.connector.read, integration.connector.write, integration.connector.approve]
related: [integration-mapping, integration-events, integration-hub]
screenshots: []
reviewed: false
---
## What this page is for
Use this page to write down how another system could be connected, and to have the text approved by another person.

**This page does not connect anything.** The installation has no adapter, no secret store and no worker. The connection is always **Not configured** and its health is always **Unknown**, also after approval.

## Who uses it
- **Support / Engineering:** writes the definition (`integration.connector.write`).
- **Tenant Admin:** reads the text and decides (`integration.connector.approve`).

## Before you start
- Your access must cover all vessels of the company.
- The operator of the installation sets the list of allowed addresses. Without this list you can save a draft for an interface, but you cannot submit it.
- You need the name of the secret store entry. You do not need the password or key, and you must not write it here.

## Step by step
1. Press **New connector definition**. Enter a short code and a name, then press **Save draft**.
2. Press **Edit draft**. Enter the type, the direction, the protocol, the sign-in method, the data areas, the start of a run, the importance and the owner.
3. Choose the **Allowed address**. You cannot type an address.
4. Enter the name and the version of the secret store entry, for example `erp/feed-key` and `1`.
5. Press **Save draft** and complete the items in the list **Blocking items**.
6. Press **Submit for review**.
7. Another person opens the definition, enters a reason and presses **Approve the text**, **Return** or **Reject**.

## What the states mean
- **Text approved:** a second person agreed with the text. No connection was opened.
- **Returned:** the text must be corrected and submitted again.
- **Retired:** the definition is not used any more. It stays readable.
- **What blocks activation:** the parts that are missing in this installation. This list is never empty.

## What you cannot do / caution
- You cannot activate, test, pause or start a connection.
- Never write a password, a key or a token in any field. Text that looks like one is refused and not saved.
- A person who wrote any version of the definition cannot decide, also not for a later version.
- An approved text does not change. Press **Start a new version** to change it.
- You cannot retire a connector while a field mapping still uses it.

## If something goes wrong
- **The address is not on the list of allowed addresses:** the operator changed the list. Choose another address or contact the operator.
- **You do not have permission to see the address and the name of the secret store entry:** only a person who writes or approves definitions sees them.
- **This record changed elsewhere:** press **Reload**, then enter your change again.

## Related pages
