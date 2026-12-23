---
key: report-builder
title: Report designer
roles: [Shore Operations, Technical Superintendent, DPA / HSEQ]
permissions: [directory.read, reporting.run.export, config.draft]
related: [analytics-reports, metric-catalog]
screenshots: []
reviewed: false
---
## What this page is for
It uses the standard reports as data sources to build, save, share with roles and run your own report on a schedule. Tabs: **Build report**, **Saved reports**, **Schedules and ready reports**.

## Who uses it
- **Office and vessel managers:** to keep the lists they use often.
- **Tenant administrator:** to share reports with roles.

## Before you start
- Building a report needs `directory.read` and the read right of the data source.
- Downloading needs `reporting.run.export`; sharing needs `config.draft`.

## Step by step
1. On **Build report**, choose the data source.
2. Tick the columns; optionally choose a vessel, a period and a grouping.
3. Type the report name; if you have the right, choose roles and press **Save report**.
4. On **Saved reports**, open the report, download CSV or Excel, or save it to your ready reports.
5. On **Schedules and ready reports**, set frequency and time (UTC) and save; produce the due runs. The server also produces due schedules by itself with your current rights.
6. Optionally tick **E-mail me when it is ready** on the schedule. The notice goes only to your own verified sign-in e-mail: report name, time, row count and a link; no report rows are sent.
7. If a saved report has a grouping, view the result as bars with **Chart** or as a table with **Table**.

## What the states mean
- **Unknown:** the field is not recorded; it is not counted as zero or empty.
- **Access required:** the field exists but you may not read it.
- **Source unavailable:** you may not read the data source.
- **Ready:** the run was saved; open it to see the result.
- **E-mail: Sending / Sent / Not sent / E-mail not configured:** the recorded state of the ready report's e-mail notice. When not sent, the reason is shown beside it (for example no verified e-mail).
- **The schedule owner no longer has a current account:** the owner's account was closed, so the run was refused without data.
- **Paused (reason shown):** the server paused the schedule because its owner has no active account, lost the right to the data source or has no verified e-mail while e-mail is sent, or because it failed several times in a row (the company rule sets how many; 5 without an approved rule). After each failure the next try waits longer. The owner presses **Start again** (or saves the schedule switched on); a person who approves company rules can also start another person's paused schedule from **Schedules the server paused**. The report is still produced with the owner's current rights.
- In the chart, **Unknown** and **Access required** groups are their own bars; they are not counted as zero.

## What you cannot do / caution
- A report contains only the records you may see; in a shared report every recipient sees only what their own rights allow.
- No e-mail recipient can be typed; only your own verified sign-in e-mail is used. Where e-mail sending is not configured, scheduled reports go only to the in-app ready reports box.
- A scheduled report is produced each time with its owner's current rights; if a right was removed, the run is refused.
- A report above the row limit is refused, never cut short.

## If something goes wrong
- **The report exceeds the row limit:** narrow the vessel or the period.
- **Sharing needs a right:** contact your tenant administrator.
- **The data could not be read:** check your connection and try again.

## Related pages
