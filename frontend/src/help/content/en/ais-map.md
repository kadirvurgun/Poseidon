---
key: ais-map
title: AIS position and map
roles: [Shore Operations, Technical Superintendent]
permissions: [directory.read]
related: [fleet-dashboard, fleet-control-tower, noon-report, voyage-live]
screenshots: []
reviewed: false
---
## What this page is for
Shows the latest **AIS observations** of your fleet from the AIS provider on a map and in a list: latitude, longitude, speed, course and observation time.

## Who uses it
- **Shore operations team:** checks the last reported position of the vessels.
- **Technical and fleet managers:** see how long a vessel has not reported AIS.

## Before you start
- The operator must configure an AIS provider in the server settings. Without one the page says so and shows no position.
- The MMSI of each vessel must be recorded in **Vessels and tugs**.

## Step by step
1. Open the page; when a provider is configured the observations appear on the map and in the list.
2. Hover over a marker on the map to see the vessel name, the AIS observation label and the observation time.
3. Filter and sort the list by state, vessel or observation time; check how old each observation is.
4. Choose **Refresh** to get the latest information.

## What the states mean
- **Observed:** the provider reported a position for this vessel; its observation time and age are shown beside it.
- **No MMSI recorded:** the vessel definition has no MMSI; no position can be looked up.
- **No observation:** the provider reported no position for this vessel.
- **Not configured (NOT_CONFIGURED):** no AIS provider is configured; no map position is shown.

## What you cannot do / caution
- An AIS observation does not replace a human record such as the noon report or the log book; it is never used instead of an official record.
- AIS data can be delayed, incomplete or wrong; read every position together with its observation time.
- External map tiles are off by default (privacy); the map is drawn with a latitude and longitude grid only. The operator can switch them on.

## If something goes wrong
- **Provider not configured warning:** ask the operator to configure the AIS provider.
- **The provider cannot be reached:** try **Refresh** again later.
- **A vessel is missing or has no MMSI:** check the MMSI in the vessel definition.

## Related pages
