---
key: setup-checklist
title: First-time setup
roles: [Tenant Admin]
permissions: [directory.read]
related: [companies, vessel-registry, fleet-groups, vessel-types, part-catalog, user-admin]
screenshots: []
reviewed: false
---
## What this page is for
The first-time setup page shows the recommended order of definitions after purchase: company details, fleet groups, vessel types, vessels and tugs, positions, training types, personnel, equipment types, equipment, part catalog, ports, suppliers, permit work types, required certificates, users and permissions. Each step counts the records in your tenant on the server. It answers: "Which master data have I not defined yet to start using the system?"

## Who uses it
- **Tenant administrator:** to complete the setup step by step and see the missing definitions.

## Before you start
- People with tenant-wide directory read permission open this page. The count of each step is calculated with your permission to read that step's own list.

## Step by step
1. Read in the summary at the top how many steps are complete.
2. On the step marked **Next step**, press **Open page**; the list of that definition opens.
3. Define the record, then come back to this page. The count is updated.
4. Continue in order until all steps are complete. The order is a recommendation, not a requirement.

## What the states mean
- **Complete:** this step has at least one active record.
- **Missing:** this step has no active record (0 records).
- **Not readable:** you may not read this step's list. No number is shown and it is not counted as missing; its state is unknown.
- The port, supplier, permit work type and required certificate steps count only the approved (effective) list version. A draft version is not counted.

## What you cannot do / caution
- The page creates or changes no record; definitions are made on their own pages.
- "Complete" only says a record exists; it does not verify that the record is correct or complete.
- A step whose page you may not open has no page button; this page neither grants nor removes access.

## If something goes wrong
- **The setup status could not be read:** check the connection and press **Try again**.
- **You do not have permission to see this page:** check your role; contact the tenant administrator.
- **A record you expect is not counted:** check that the record is not deactivated or that the list is approved.

## Related pages
