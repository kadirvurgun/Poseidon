---
key: digital-assets
title: Digital infrastructure inventory
roles: [Technical Superintendent, Master, Shore Operations]
permissions: [cyber.asset.read, cyber.asset.write]
related: [cyber-control, cyber-incident, cyber-readiness]
screenshots: []
reviewed: false
---
## What this page is for
Keep the digital infrastructure of every vessel you can see in one list: network devices, servers, workstations, OT controllers, navigation, communication and satellite terminals. For each entry you declare the device class, maker, model, software/firmware version, type approval or certificate reference, connection state and the day it was last checked. The entries are the same system inventory that cyber controls and cyber cases refer to; it is not a separate list.

## Who uses it
- **Technical superintendent / ship's officers:** add, update and retire entries.
- **Cyber security officer:** follows entries that need review and uses them in controls.
- **Other authorized users:** view the list and the history of an entry.

## Before you start
- Viewing needs the cyber asset read right; adding and changing needs the cyber asset write right and edit rights on the vessel.
- Linking equipment is offered only if you may read the equipment register, and it is optional.
- How old the last check may be, and whether four-part software versions such as 2.1.0.4 are allowed, is a company rule (**Cyber inventory rule**, Parameters and system definitions › Company rules tab). One person enters it and another person approves it. The list page shows the approved rule and its limit; without a rule it says that no limit is defined, and no number of days is assumed.

## Step by step
1. The list shows the entries of every vessel you can see with a vessel column; use the vessel, device class, connection state, criticality, review and status filters.
2. With **New** choose the vessel first, then enter a code and a name. The other fields are optional.
3. Leave a field you do not know empty: it stays "Unknown" and is never filled in for you.
4. Enter the software version as the device shows it; a value that looks like a network address is refused. If the company rule allows it, a four-part version such as 2.1.0.4 is accepted in this field only, and only as the whole value (e.g. "2.1.0.4", "v2.1.0.4 build 7"); a port ("10.0.0.1:8080"), a second address, a prefix such as "/24", IPv6, MAC or a password is refused.
5. Open a row and change it with **Edit**; the last check day cannot be after today.
6. Retire an entry that is no longer used with **Retire** and a reason of at least 10 characters; if needed, restore it on its record page.

## What the states mean
- **Review required:** at least one of device class, IT/OT, criticality, manufacturer, model, software version, type approval, connection state or last check is not declared.
- **Review required — last check older than the company limit:** the approved rule sets an age limit and the last check day is older. Without a limit this reason never appears.
- **Declared complete:** a person filled all of these fields. It does not mean that the system is secure, approved or ready.
- **Unknown:** the field is not declared; it never counts as "no" or "not applicable".
- **In inventory / Retired:** the entry is in use or retired; a retired entry stays in the history and in the cases that name it.

## What you cannot do / caution
- POSEIDON does not scan networks or devices; the list is only what people declared.
- Passwords, keys, network addresses, ports or exploit details cannot be entered; such text is refused.
- A retired vessel takes no new entry; existing entries can still be corrected.
- The type approval field is a reference only; the certificate itself stays in document management.
- Every change is written to the entry history and the action history; values are not shown in the action history.

## If something goes wrong
- **This code is already used on the vessel:** choose another code.
- **Someone else changed the record:** refresh the page and try again.
- **The vessel is retired and takes no new record:** create the entry on an active vessel or have the vessel reactivated.
- **You are offline:** try again when the connection is back; nothing is queued on this page.

## Related pages
