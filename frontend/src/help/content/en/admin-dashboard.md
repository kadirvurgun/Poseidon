---
key: admin-dashboard
title: Administrator dashboard
roles: [Tenant Administrator]
permissions: [directory.read]
related: [user-admin, tenant-configuration, system-health, audit]
screenshots: []
reviewed: false
---
## What this page is for
The administrator dashboard shows the waiting work of tenant administration: invitations that are not accepted, invitation e-mails that were not sent, parameter changes that wait for a decision and a notification service that did not run on time.

## Who uses it
- **Tenant Administrator:** to see that user and setting work is not stuck.

## Before you start
- You need directory read permission (`directory.read`) and the module read permission of at least one main list of this page. Lists you may not read are not on the page.
- The page opens for the whole tenant; there is no vessel selection.

## Step by step
1. Open the page. The time of the calculation is at the top.
2. In **User invitations that are not accepted**, open the record and renew or cancel the invitation.
3. In **Invitation e-mails that were not sent**, read the reason and have the e-mail settings checked if needed.
4. In **Parameter changes that wait for a decision**, open the change and review it.
5. When the work is done, come back and press **Refresh**.

## What the states mean
- **There is no open record in this list:** the source was read and no open record was found. This does not prove that there is no work to do.
- **This module has no record yet:** the state is unknown, not zero.
- **The source could not be read:** the list cannot be shown now. The code next to it names the reason.
- **Expired:** the invitation link can no longer be used; a new invitation is needed.
- **Never ran / Run was interrupted:** the notification service did not work at the expected time. Notifications may be late.

## What you cannot do / caution
- The page changes no record and gives no authority. The lists are not a readiness, safety or fitness decision.
- The page shows no name, e-mail address or other personal data. You open the person on the user screen if you are authorised.
- Administrator permission gives no right to make an operational or safety decision.

## If something goes wrong
- **The data could not be read:** check your connection and press **Try again**.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A record you expect is not in the list:** each list shows at most 25 records. Look for it on the screen that owns it.

## Related pages
