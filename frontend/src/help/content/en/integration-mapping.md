---
key: integration-mapping
title: Field mappings
roles: [Tenant Admin, Support / Engineering]
permissions: [integration.connector.read, integration.mapping.read, integration.mapping.write, integration.mapping.approve]
related: [connector-catalog, integration-events, integration-hub]
screenshots: []
reviewed: false
---
## What this page is for
Use this page to say which field of another system fills which field of POSEIDON, and to have this approved by another person.

**This page does not move data.** You can check the mapping with sample values that you type in. Runs use the approved version and start on the page **Connector definitions**.

## Who uses it
- **Support / Engineering:** writes the mapping and checks it (`integration.mapping.write`).
- **Tenant Admin:** reads the mapping and decides (`integration.mapping.approve`).

## Before you start
- The connector definition must exist. It must receive data and cover the data area of the mapping.
- Your access must cover all vessels of the company.
- Have the list of fields of the other system ready.

## Step by step
1. Press **New field mapping**. Choose the connector, a short code and the target, then press **Save draft**.
2. Press **Edit draft**. Add each source field with its path, for example `/vessel/name`, and its type.
3. Mark the source field that identifies the record. First mark **The value does not change**, then **Identifies the record**.
4. Under **Add target field**, choose a field. Choose its source field, the conversion steps and what happens if a value cannot be read.
5. Press **Save draft** and complete the items in the list **Blocking items**.
6. Under **Check with sample values**, enter made-up values and press **Check**.
7. Press **Submit for review**. Another person then approves, returns or rejects the mapping with a reason.

## What the states mean
- **All sample values could be assigned:** the mapping can convert these values. It does not prove that real data is correct.
- **Refuse the row, Hold the row for review, Stop the run:** what the mapping says should happen with such a row.
- **Sent empty** and **Not present:** two different cases. The value for a missing field is used only when the field is not present.
- **Text approved:** a second person agreed with the mapping. Runs use this version when the connector is put into use with it.

## What you cannot do / caution
- Use only made-up sample values. Do not enter real names, document numbers or passwords.
- The sample check does not check links to existing records. The target module checks them during an import.
- Fields that only POSEIDON sets, for example a verification status, cannot be a target.
- You cannot write a formula or a program. Only the listed conversion steps exist.
- A person who wrote any version cannot decide. An approved mapping does not change; start a new version. A connection in use keeps its version until its use ends.

## If something goes wrong
- **The fields of the target changed after the last save:** open the draft, check the assignments and save again.
- **The type of the value does not fit:** add a conversion step, for example **Read as a date**, or correct the type of the source field.
- **This record changed elsewhere:** press **Reload**, then enter your change again.

## Related pages
