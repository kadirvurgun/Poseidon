---
key: integration-hub
title: Integration hub
roles: [Tenant Admin, Support / Engineering, Regulatory / Assurance]
permissions: [import.read, assurance.inspection.read, audit.read, integration.connector.read, integration.mapping.read, integration.run.read]
related: [connector-catalog, integration-mapping, integration-events, industry-assurance]
screenshots: []
reviewed: false
---
## What this page is for
This is where you define your company's connections to outside systems (ERP, webhook, REST API, SFTP, e-mail) as **integration profiles**. Profiles are listed in a grid; from here you create, view, edit, test, enable, disable or delete a profile. The connector catalog, field mappings and transfer runs open from **Advanced integration tools**.

## Who uses it
- **Tenant Admin and Support / Engineering:** define, test and enable profiles.
- **Regulatory / Assurance:** follow imports and runs that wait for review in the advanced tools.

## Before you start
- Without the permission to manage integrations you can view the grid and the profiles, but New, Edit, Test, Enable, Disable and Delete are not available to you.
- Have the outside system's (https) address and the name of the entry in the operator's secret store ready. Passwords, tokens or keys are never typed on this page.
- For an ERP connection, know whether the outside system is SAP S/4HANA, Microsoft Dynamics 365 Business Central or Logo.

## Step by step
1. Open the page. Search the grid; narrow the list with the status, type and direction filters.
2. Press **New**. In the **General** part of the form choose the name, company, connection type, direction and schedule.
3. In the **Connection** part enter the address, the authentication method and the name of the secret entry. **Save** stores the profile as a draft; missing fields are listed.
4. If the type is **ERP system**, choose the **ERP system**. The profile's **Mapping** tab shows that system's **ERP mapping template**: for supplier, purchase order, purchase order line and purchase invoice it lists the POSEIDON field, the ERP field, whether it is required and the direction (POSEIDON → ERP or ERP → POSEIDON).
5. For an outbound profile, tick the **Events to send** in the **Mapping** part of the form (inbound profiles have no events). In the profile's view, the **Events** tab lists what was delivered.
6. Press **Test connection**. The server sends a real request; the result appears in the **Last connection test** column.
7. Switch on a complete profile whose current version passed the test with **Enable**. To change or delete it, press **Disable** first.
8. For advanced mapping or run review, open **Connector catalog**, **Field mappings** or **Transfer runs and events** under **Advanced integration tools**.

## What the states mean
- **Draft:** the profile is saved but not enabled yet; it may have missing fields.
- **Enabled:** the selected events are sent to the outside system.
- **Disabled:** sending stopped; the profile can be edited again.
- **Not verified (ERP mapping template):** the template was not tested against a real customer system. Verify the field names on the customer's version; a successful connection test does not make the template verified either.
- **Profile changed since, test again:** the last test belongs to an earlier version.

## What you cannot do / caution
- An enabled profile cannot be changed or deleted; disable it first.
- Only https and public internet addresses are accepted, unless the operator also allows company network addresses; redirects are not followed, and no answer within 10 seconds counts as a timeout.
- A connection test that signs in and enabling work only with addresses on the list the server administrator allowed; the **Allowed address list** field shows whether the address is on it.
- A sample (fictional) record cannot be enabled.
- A connection test is available only for HTTPS connections for now.
- Deleting is permanent; the profile's delivery history is deleted too.
- The company of a profile cannot be changed after saving.

## If something goes wrong
- **The profile changed while you were viewing it:** the current version was loaded; enter your change again.
- **Run a successful connection test of this version:** if you changed the profile, run the test again.
- **The mapping templates could not be loaded:** check your connection and refresh the page.
- **Another profile in this company has the same name:** choose a different name.

## Related pages
