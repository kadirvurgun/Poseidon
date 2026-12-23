---
key: tug-weather
title: Towage weather
roles: [Tug Master, Tug Operations Coordinator, Shore Operations]
permissions: [mode.tug, tug.read, tug.write]
related: [tug-readiness, tug-assignment, towage-risk-briefing]
screenshots: []
reviewed: false
---
## What this page is for
You write down a weather forecast or an observation for a towage job, from a source that you name. The tug readiness check reads the verified records for the planned time of the job. POSEIDON fetches no weather itself, and this page never gives GO: the assigned Tug Master decides.

## Who uses it
- **Tug operations coordinator / Shore operations:** write down and correct forecasts.
- **Second person:** compares a record with its source and verifies or returns it. This is never the person who wrote or corrected it.
- **Tug Master:** writes down what was observed on board and reads the check before the decision.

## Before you start
- The towage job must exist. You need tug read access to see the page and tug write access to write.
- The company needs approved **Towage weather limits** on the company rules page: wind, gust, waves, visibility and current for each type of work, how old a record and an observation may be, and how close to the start an observation must be made. One person enters them and another person approves them. Without them the check stays Unknown.

## Step by step
1. Open **Weather records** from the Weather row of the **Operation readiness gate**, or open this page and choose a vessel and a job in the column filters.
2. Press **New**, choose the towage job and the type: forecast or observation.
3. Name the source, and enter when it was issued and the time it is valid for. Times are in your local time.
4. Enter the values. Leave a value empty when the source does not give it.
5. Press **Save**. The record is a draft and does not count yet.
6. Another person opens it, compares it with the source, gives a reason and presses **Verify** or **Return**.
7. Choose the job in the filter to see **Check of the planned time**.
8. If a value was wrong, open the record, press **Correct** and give a reason. The earlier version stays in **History**, and the new version must be verified again.
9. If the record belongs to another job, press **Ask for withdrawal** and give a reason. The record goes on counting. Another person, who neither asked for it nor wrote the record, opens it and chooses **Confirm the withdrawal** or **Keep the record**.

## What the states mean
- **Pass:** verified forecasts that are not too old cover the whole planned time, a verified current observation was made close enough to the start, and every value is within the approved limits. A value equal to the limit is within it.
- **Fail:** a value is above a limit, or the visibility is below its limit.
- **Unknown:** a gap in time, no current observation, a record that waits for verification or is too old, an empty value or a missing limit.
- **Draft / Verified / Returned / Withdrawn:** only a verified record is used by the check.
- **Withdrawal requested:** somebody asked to take the record away. Until another person confirms, it counts exactly as before, and nobody can correct or verify it.
- **Not for the present request:** the job was changed after the record was written, or its area is another one. Write the weather for the present job.
- **Bad weather is recorded for another request of this tug at the same time:** bad weather that is recorded for an earlier version of the job or for another job of the tug is never left out. In the same area or at the same place it counts in full. For this job at another place the check stays Unknown.
- **Older than allowed:** more minutes have passed since the issue time than the company allows.

## What you cannot do / caution
- You cannot delete a record. Correct it, or ask for its withdrawal. One person alone never takes a record away, also not an unverified one.
- Whoever asked for or confirmed the withdrawal of bad weather cannot give the GO for that job. A correction that hides a verified value stays Unknown until a second person verifies it.
- If several sources or places are recorded for the same time, the worst value counts. Only the newest issue of the same source, place and type counts.
- Values for different places do not complete each other.
- An observation says only what was seen. It cannot cover the time after it was issued.
- You cannot verify a record that you wrote or corrected, also when you have all permissions.

## If something goes wrong
- **"Check the highlighted fields":** correct the marked field. The valid time ends after it starts and lasts at most 16 days; the gust is not below the wind.
- **"Someone else changed this record":** reload and check the new values.
- **Unknown although a record exists:** read the reasons under **Check of the planned time**. They name the gap, the old record, the missing value or the missing limit.

## Related pages
