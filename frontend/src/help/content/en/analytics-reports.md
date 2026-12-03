---
key: analytics-reports
title: Reports
roles: [Shore Operations, Technical Superintendent, DPA / HSEQ]
permissions: [directory.read]
related: [executive-dashboard, metric-catalog, certificate-command-center, safety-events]
screenshots: []
reviewed: false
---
## What this page is for
The reports page lists the standard reports and shows the table of the report you open. It answers: "What is the full list of these records for the vessels I may see?" The fleet inventory, certificate dates and open safety actions reports work. The dataset of the other standard reports is not active yet.

## Who uses it
- **Shore Operations / Technical Superintendent:** to follow the fleet inventory and certificate dates.
- **DPA / HSEQ:** to follow open safety actions and their due dates.

## Before you start
- You need directory read permission (`directory.read`). The certificate report also needs `certificate.read`, the safety actions report `hse.safety_event.read`. A report you may not read is not listed.
- **Download CSV** needs a separate export permission (`reporting.run.export`).

## Step by step
1. Press **Open report** on a report in the list. The certificate report opens with the 30 days that start today.
2. If needed, set **Vessel**, **From** and **To**, then press **Apply**.
3. Read the notices above the table. Vessels without records, or whose records could not be read, are named there.
4. Press the vessel code of a row; the source record or source list opens.
5. In long reports, change page with **Previous** and **Next**.
6. Press **Download CSV** to get the same rows as a file. The file contains all rows for the filters on the page.

## What the states mean
- **Dataset not active:** this report cannot be calculated yet. It is not an empty result.
- **Unknown:** the field was not recorded. The file shows `UNKNOWN`.
- **Access required:** the field exists, but you may not read it. The file shows `ACCESS_REQUIRED`.
- **Review required (date state):** the dates of the certificate are missing or contradict each other.
- **Not recorded (verification):** there is no verification record for the certificate. It does not count as verified.
- **Overdue:** the due date of the action (UTC calendar) has passed and the action is still open.

## What you cannot do / caution
- The page changes no record, designs no report and schedules no report.
- The administrative state of a vessel is not recorded in the system, so the inventory shows it as Unknown.
- Certificates without an expiry date are listed in every period, so that they are not missed.
- A report above 10,000 rows is refused, never shortened. Narrow the vessel or the period.
- A downloaded file is a copy of that moment. Keep it under your personal data and company rules.

## If something goes wrong
- **The data could not be read / The file could not be created:** check your connection and try again.
- **You do not have permission for this information:** check your role; contact your tenant administrator if needed (13.03 §10).
- **A row you expect is missing:** clear the period filter and read the coverage notices above the table.

## Related pages
