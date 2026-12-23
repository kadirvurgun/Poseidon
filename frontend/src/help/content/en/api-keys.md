---
key: api-keys
title: API keys
roles: [Tenant Admin, Support / Engineering]
permissions: [integration.connector.read, integration.connector.write]
related: [integration-hub, integration-events, vessel-registry, purchase-orders]
screenshots: []
reviewed: false
---
## What this page is for
Create time-limited API keys so that an outside system (ERP, reporting tool, customer portal) can **only read** vessel and purchase order data in POSEIDON, and revoke them when needed.

## Who uses it
- **Administrator with the integration right:** creates keys, chooses their scopes and lifetime, revokes them.
- **Technical person setting up the outside system:** receives the key from the administrator through a secure channel and adds it to its requests.

## Before you start
- Decide which system will use the key and which data it needs to read (vessels, purchase orders).
- If the key is limited to one company, the company must exist on the **Companies** page.

## Step by step
1. Choose **New**; give the key a recognisable name and, if needed, choose the company.
2. Tick the scopes and type the number of days it is valid; choose **Create key**.
3. Take the key that appears with **Copy** and pass it to the administrator of the outside system through a secure channel. The key is shown only once.
4. The outside system adds Bearer and the key in the Authorization header of every request and reads the vessel and purchase order lists.
5. Select a key that should no longer be used and close it with **Revoke**, giving a reason.

## What the states mean
- **Valid:** can be used until its end date.
- **Expired:** the end date has passed; requests are refused.
- **Revoked:** a person closed it with a reason; requests are refused.

## What you cannot do / caution
- A key is read only; it cannot change any record.
- The server keeps only a fingerprint (hash) of the key and its first characters (key hint); the key cannot be shown again. If it is lost, create a new one and revoke the old one.
- The number of requests per minute is limited; requests above the limit are turned away.
- Every use is written to the security audit. Do not put a key in an e-mail body, a chat or source code.

## If something goes wrong
- **The outside system is refused access:** check the state and scopes of the key; create a new one if it expired.
- **You left the page without copying the key:** the key is lost; create a new one and revoke the old one.
- **Someone else changed the record:** refresh the page and try again.

## Related pages
