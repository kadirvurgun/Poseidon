---
key: safety-intelligence
title: Safety control status
roles: [DPA / HSEQ, Master]
permissions: [control.read, evidence.read, file.read, applicability.read]
related: [fleet-control-tower, fleet, requirements]
screenshots: []
reviewed: false
---
## What this page is for
Shows the safety controls of one vessel with their requirement, evidence rule and verification state.

## Who uses it
- **DPA / HSEQ and Master:** to see which control is verified and what is missing.

## Before you start
- All of the control, evidence, file and applicability read permissions are needed.
- The page opens on the control status of every vessel in your scope; choose a vessel to see one.

## Step by step
1. Narrow to one vessel if needed.
2. Press a row; the control and its requirement open beside the list.
3. Check the codes in the **Missing data** column.
4. For a correction open the vessel from **Fleet** and go to the control record.

## What the states mean
- **Verified:** a person recorded a verification and it has not expired.
- **Review required:** a verification exists but it expired or the source changed.
- **Unverified:** there is no verification record.
- **Verified on and Verifier:** the last recorded verification, also when it has to be reviewed again.
- **Declared validity:** comes from the dates that a user entered.

## What you cannot do / caution
- Verified does not say that the control is effective or that the requirement is met.
- The applicability decision and the port exposure are not held in this list.

## If something goes wrong
- **The record could not be loaded:** check the connection and use **Reload**.
- **You do not have the server permission:** check your role and vessel context; contact the tenant administrator if needed.
- **Application error:** report the Correlation ID, screen, time and steps to the support team.

## Related pages
