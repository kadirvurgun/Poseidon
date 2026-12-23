# SCREENS-READONLY-A: read-only vessel and operation screens

- Branch: `feature/screens-readonly-a` (base `2b810738`)
- State: `AUTHORED_UNVERIFIED`. No build, typecheck, test or browser run was executed (user cadence 01.11.2026).
- Sources: 13.05 screens 38, 56, 57, 72, 77-84, 89, 115 and 129-131; 59.01 (vessel), 60.01 (ship operations), 60.02 (tug);
  `docs/reports/screen-inventory-20261203.md`.
- Limit of the package: read only. No new endpoint, write, migration, permission or dependency. The S1 scope files are unchanged.

## Delivered

| 13.05 | Screen | Route | Vessel | Opens with |
| --- | --- | --- | --- | --- |
| 56 | `my-vessel` | `/app/my-vessel?vessel=` | required, ship or tug | directory read |
| 84 | `tug-workspace` | `/app/tug-workspace[?vessel=]` | optional, tug | tug read |
| 57 | `operations-workspace` | `/app/operations-workspace[?vessel=]` | optional, ship | one main list |
| 89 | `ship-operations` | `/app/ship-operations?vessel=` | required, ship | port or fuel read |
| 77 | `vessel-type-hub` | `/app/vessel-type-hub[?vessel=]` | optional, ship or tug | directory read |
| 78-83 | `tanker-workspace`, `oil-tanker-workspace`, `chemical-tanker-workspace`, `gas-tanker-workspace`, `bulk-workspace`, `container-workspace` | `/app/<screen>[?vessel=]` | optional, ship | directory read |
| 38 | `special-ship-profile` | `/app/special-ship-profile[?vessel=]` | optional, ship | directory read |
| 129 | `voyage-live` (PARTIAL) | `/app/voyage-live?vessel=` | required, ship | noon or deck log read |
| 131 | `arrival-readiness` (PARTIAL) | `/app/arrival-readiness?vessel=` | required, ship | noon or port read |
| 115 | `environmental-ops` (PARTIAL) | `/app/environmental-ops?vessel=` | required, ship | engine, deck or fuel read |
| 72 | `colreg-navigation` (PARTIAL) | `/app/colreg-navigation?vessel=` | required, ship | deck log read |
| 130 | `watch-handover` (PARTIAL) | `/app/watch-handover?vessel=` | required, ship | deck or engine log read |

- All 17 screens use the existing registry, page and read: `GET /api/v1/command-dashboards/{screen}?vesselId=`
  (`GetCommandDashboard`, `NATIVE-READ-1`, `DirectoryRead`).
- The six type workspaces are one definition. The type only selects the ships and the missing type-specific source.
- A ship is placed in a type workspace only by whole words of its recorded ship type (`VesselTypeWorkspaces`). A missing,
  unknown, withheld, unreadable or unrecognised type is never guessed. Those ships stay visible in their own lists, and the
  type count is then a lower bound.
- A row can carry recorded values (`facts`) with the field names of the owning module. An unknown value is left out.
  A text above 500 characters is cut and says so.
- A ship screen answers 404 for a tug, and a tug screen answers 404 for a ship.
- No live position, ETA calculation, threshold, arrival clearance, COLREG assessment or accepted handover is produced. Pages
  say what their source does not prove.
- TR and EN guides for 17 screens; text in 17 languages. The other 15 languages are machine drafts.

## Contract change

`CommandRow` has a new array `facts: [{ key, value }]`. `CommandFactDto.key` can now hold the profile field names. OpenAPI and
`api.d.ts` must be regenerated at the bundle gate. No path, operation or security profile changes.

## Not done: records and endpoints that are missing

| Screen | Missing source |
| --- | --- |
| `voyage-live` | voyage record (60.01), live position source (AIS or sensor) |
| `arrival-readiness` | arrival assessment and its own human approval and grant; a departure approval must not be reused |
| `watch-handover` | handover record accepted by the outgoing and the relieving officer (60.01 §11), write endpoints and grant |
| `colreg-navigation` | navigation observation record: lookout, target, CPA/TCPA, safe speed, rule reference (60.01 §13) |
| `environmental-ops` | oil, garbage and ballast record books, tank and special area data (62.02) |
| `ship-operations` | operation plan, person in charge, toolbox talk, permit and Master approval (60.01, 11.01) |
| type workspaces, `vessel-type-hub` | published type catalog version and type profile record (59.01); only an internal catalog draft exists |
| tanker, bulk and container workspaces | cargo profile: inert gas, heating, coating compatibility and similar 11.01 fields |
| `gas-tanker-workspace` | containment, pressure and temperature, ESD, gas detection, boil-off and reliquefaction records |
| `special-ship-profile` | ship code profiles (for example SPS or IGF) and their applicability decision |

Also open:

- The ship type is free text. A controlled type field would replace the word match.
- Logs of tugs that have daily logs in cross mode are not shown, because the operation screens cover ships only.
- Log lists are ordered by save time. A corrected old log therefore moves up; its own date is shown in the row.

## Checks

| Check | State |
| --- | --- |
| `CommandDashboardsTests` (domain, with the type word table) | DEFERRED |
| `ReadOnlyVesselScreensApiTests` (PostgreSQL, trait `SCREENS-READONLY-A`) | DEFERRED |
| Updated `CommandDashboardApiTests` and `WorkspaceTests` (the menu of a plain vessel reader has 9 more entries) | DEFERRED |
| `CommandDashboardWorkspace.test.tsx`, navigation, help and locale guards | DEFERRED |
| `scripts/i18n_untranslated.py --prefix copies.CommandDashboard_tsx_copy` | run: 0 missing, 0 extra; the new text has no untranslated value (2 older words are equal in FR and IT) |
| OpenAPI export, `api.d.ts`, S1 counts | DEFERRED to the bundle gate |
| Visual check (light, dark, narrow, RTL) | DEFERRED |
