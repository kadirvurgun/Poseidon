---
key: cyber-resilience
title: Cyber resilience
roles: [Technical Superintendent, Master, Shore Operations]
permissions: [cyber.asset.read, cyber.control.read]
related: [cyber-control, cyber-readiness, digital-assets, cyber-incident]
screenshots: []
reviewed: false
---
## What this page is for
You follow the backup restore tests of every vessel you can see in one place. The **Vessel overview** shows for each vessel the systems that need a test, how many pass, failed, are overdue, have no test, are not checked or unknown, the newest test, the next test due and the number of open cyber cases. **Restore tests** lists the tests of all vessels with the measured recovery time and data loss next to their targets.

## Who uses it
- **Technical superintendent / cyber security officer:** follows overdue, failed or unchecked tests.
- **Master and officers:** see their vessel and open the row to go to the vessel's cyber control screen.
- **Other authorised users:** view and export the list.

## Before you start
- You need the cyber asset read and cyber control read rights. The number of open cyber cases is shown only with the cyber case read right.
- The recovery time target, the data loss target and the test period are a company rule (**Required cyber controls and recovery targets**, Parameters and system definitions › Company rules tab). One person enters the list and another person approves it. Without an approved list no target or period is assumed.
- Tests are not recorded on this page; they are recorded on the vessel's cyber control screen and checked by another person. **New** in **Restore tests** asks for the vessel and opens that form.

## Step by step
1. Start with the **Vessel overview**; use the status, review and vessel filters.
2. Open the row of a vessel: its cyber control screen opens, where tests are recorded and checked.
3. Switch to **Restore tests** to filter the tests of all vessels by result, check state and vessel.
4. The "Newest test of the system" column marks the test that decides the system's state; older tests stay as history.
5. Use the export command to download the list as CSV.

## What the states mean
- **Not configured:** there is no approved list of required cyber controls; targets and period are not defined. Review is required; it does not mean "OK".
- **Failed:** the newest test of a system that needs a test missed a target or failed its integrity check (also before it is checked).
- **Review required:** a system that needs a test has no test, an overdue test, a test not yet checked, a returned test or an unknown result; or a system has no chosen criticality, or no system is recorded on the vessel.
- **Targets met:** the newest test of every system that needs one was checked by another person and is within the targets and the period. It is not a class, flag or safety approval.
- **No system needs a test:** the criticality of the recorded systems is not one the list requires a test for.
- **Overdue:** more time than the period of the approved list has passed since the test was completed.
- **Unknown:** data loss is unknown, coverage is partial or integrity was not checked; never counted as zero or "OK".

## What you cannot do / caution
- POSEIDON does not run backups or restores; tests are declarations by people.
- Records on this page are read-only and a recorded test is never edited or deleted; recording and checking tests happen on the vessel's cyber control screen.
- Without the right to see open cases the column says "Not visible to you"; that is not zero.
- At most 500 tests are shown; the page says so when there are more.

## If something goes wrong
- **Every vessel is "Not configured":** enter the list of required cyber controls and have another person approve it.
- **You may not read:** ask your administrator for the cyber asset and cyber control read rights.
- **You are offline:** try again when connected; the values shown may be out of date.

## Related pages
