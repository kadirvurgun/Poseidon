# UAT5-SCREENS-20261207: companies and users as grid + side panel, person names instead of ids

Status: AUTHORED, locally verified on branch `feature/uat5-screens-20261207`. This is not an accepted gate. CI (PostgreSQL integration tests) and independent QA are still open.

Source: PO design proposal (definition screens as grid + side panel; screens 004, 021 "Kullanıcılar"), UAT2 open items "companies list conversion" and "person names in the user-admin API", PO tests T20 (people shown by 8-character id), T28 (confidential reporter shown as a UUID) and T34 (defect record actor shown as a raw id).

## Delivered

- **Companies** (`/app/companies`, `ProductApp` companies tab, new `CompanyGrid`):
  - `DefinitionGrid` with server search (code or name, applied 350 ms after typing), paging, and a legal-entity status column with status chips (Draft / Active / Inactive).
  - The status comes from `GET /hr/legal-entities` and is shown only when the caller may read it. Otherwise it reads "Görünmüyor" / "Not visible", never "active".
  - A row opens the side panel with code, name, status and version.
  - Edit opens the existing `DirectoryEditor` in the panel. It uses the versioned `PUT /companies/{id}`, the draft guard and idempotency.
  - Deactivate / reactivate / activate go through the existing 52.01 command `POST /hr/legal-entities/{id}/status` (`hr.legal_entity.write`). Each needs a reason and a confirmation, and sends the expected version and an Idempotency-Key.
  - A missing-data refusal (422) lists the fields. A version conflict offers a reload. An unconfirmed outcome is retried with the same key.
  - There is no delete: a company with history is made inactive.
  - The server rules are unchanged: tenant scope, `canEdit`, version checks, and the activation completeness check.
- **User administration** (`/app/user-admin`):
  - The member list is a `DefinitionGrid` whose first column is the person.
  - `/app/user-admin/{id}` and `/app/user-admin/new` open the side panel beside the grid. The grid keeps the filters the panel was opened from.
  - The panel offers view, invite, grant editing, lifecycle and delegations. Revoke now asks for confirmation.
  - Only the existing commands are used. There is no credential or password handling.
- **Server person labels:**
  - `AccountPersonLabels` serves two places: the `displayName` and `nameState` on `MembershipAccessSummaryDto` (list and detail), and `people` on `MembershipAccessDto`, which labels the history grantors.
  - The rule: an account → person link is personnel data (`hr.employment.read` + `crew.read`, the same as the tug and crew directories), and the name follows the crew identity policy (`HrEndpoints.Label`).
  - States: Visible, NotRecorded, Restricted, Unavailable, NotLinked. Command results leave the label Unavailable. The detail read is the one that resolves it, so there is no personnel read inside a command transaction.
- **App-wide names** (coordinator scope extension):
  - New read `GET /api/v1/people/accounts?id=…`. It takes up to 50 ids, same rule, and every id reads Restricted for a caller without the rights. It is audited as `HrRead` and profiled as NATIVE-READ-1.
  - New `person-directory.tsx` (`PersonRef`, `usePersonLabels`): one batched read per render burst.
  - The screens now show the name, "Siz", "Adı gizli kişi", or "Adı tanımsız kişi · ref" instead of raw ids or 8-character ids:
    - defect records (T34)
    - safety event reporter after the authorised identity read (T28; the reveal rule is unchanged)
    - HR leave balance proposer/decider, HR state changes and field revisions
    - HR account links and their select
    - Reward people and options (T20)
    - MOC steps and decisions
    - PMS requested/decided by
    - service report verifications
    - ship ops events
    - certificate assertion
    - daily report reviewer, daily review source, human decision trace
    - profile field provenance
    - control evidence and regulatory qualification owner options
- `person-label.ts`: NotRecorded and NotLinked now read as "no name" (plain sentence with a reference), not as "hidden".
- The contracts are regenerated: OpenAPI (845 paths), `api.d.ts`, and the endpoint profile for the new read. No mutation route changed, so the S1 counters are unchanged.
- i18n: `CompanyGrid_copy` is new and `UserAdmin_tsx_copy` gains 3 keys. TR and EN are written; the other 15 locales use the English text as a fallback.

## Not changed

These areas belong to other packages: audit history, HR approval gating, risk and workflow, the safety cross-type list and the access matrix.

Record numbers and file references that are not people still show short reference numbers on purpose. The tug directory names (`tug-names.tsx`) already resolve people themselves.

## Verification (07.12.2026, local)

- `dotnet build Poseidon.slnx -c Release`: 0 warnings, 0 errors.
- Non-DB API tests (`--filter-not-trait Category=Integration --filter-not-trait Category=Performance`): 716/716 passed.
- `npx tsc -b`: exit 0. `npm run -s lint`: exit 0.
- vitest, covering i18n, theme, lib, patterns and the touched screens (49 files): 532/532 passed.
- vitest, the whole `src/product` folder: 275 files, **3341/3341** passed.
- `py -m unittest scripts.test_s1_audit_contract`: OK.
- `py scripts/test_endpoint_profiles.py`: OK (6 tests).
- `py scripts/test_regression_inventory.py`: OK.
- DEFERRED (PostgreSQL, CI): `Member_list_names_the_person_only_for_readers_of_personnel_links` and `Account_label_read_is_bounded_and_restricted_without_personnel_rights` (trait UAT5-SCREENS-USER-NAMES).
- Playwright screenshots were not taken.

## Open

- CI and independent QA.
- A visible name needs a person record with protected identity storage and an approved, active account link. The seed has no such link, so UAT shows "Kişi kaydı bağlı değil" until HR links accounts.
