# UAT5-ACCESS-EDITOR-20261207: governed tenant roles, role × module access editor

Status: AUTHORED, locally verified on branch `feature/uat5-access-20261207` (see Verification). This is not an accepted gate. The PostgreSQL
integration tests are written for CI (Docker is not used locally). CI and independent QA are still open.

Traceability ID: `UAT5-ACCESS`. PO design page 021 "Kullanıcılar ve erişim" (role × module grid with the levels Yok / Görüntüle / Oluştur / Onayla / Yönet, "+ Yeni rol", "Kapsam",
"BU ROLÜN MENÜSÜ · ÖNİZLEME").

## Source

| Locator | What it fixes |
|---|---|
| `54.02_POSEIDON_Rol_Grup_Menu_ve_Islem_Yetkileri_Tam_Analiz_Rev4(1).docx` paragraphs 22–66 | RoleDefinition / RoleRevision; code `^[A-Z][A-Z0-9_]{2,63}$`; DRAFT → PUBLISHED; maker ≠ approver; content hash |
| same, paragraph 70 | the permission catalog is product-controlled; a tenant combines it and never invents permissions |
| same, paragraphs 153–182 | grant ceiling; a beneficiary is neither maker nor checker; `role.draft` + `role.publish` |
| same, paragraphs 183–220 | revision lifecycle; revise from a source revision; rollback is a new revision; history is never rewritten |
| same, paragraphs 259–286 | role editor, review/publish with before/after, own increase blocked |
| same, paragraphs 737–759 | a permission matrix in the UI never enforces anything; the server decides |
| same, paragraphs 760–761 | change reason 1–1000 characters |
| same, paragraphs 790–816 | AI is advisory only: no decision right |
| `52.02_POSEIDON_Hesap_Ayarlari_ve_Yetkilendirme_Islem_Analizi_TR_Rev3.docx` paragraphs 86–88, 128, 148–151 | a user cannot widen their own authority |
| same, paragraphs 134–137 | audit with the permission set before/after |

## Delivered

- **Domain** `backend/Poseidon.Domain/TenantRolePolicy.cs`:
  - **Modules and levels.** Eleven modules: today, fleet, operations, safety-permit, safety-risk, technical, personnel, compliance, dashboards, reports, settings. Five levels: None < View < Create < Approve < Manage. Levels are cumulative.
  - **Documented mapping.** Each server permission is placed by its longest prefix into exactly one module, then classified to a level:
    - Approve: a decision authority, or a final verb such as approve, verify, sign or close;
    - Manage: sensitive identity/medical reads and template, catalog or settings writes;
    - View: `*.read`;
    - Create: everything else.
  - **Excluded permissions.** These are never grantable by a role: identity administration (`membership.*`, `role.*`), mode switches, `audit.read`, UAT and pilot gates, record purge approval, and regulatory verdict/attest/qualify and reconciliation sign. `TenantRoleCatalogTests` fails when a new server permission is not placed deliberately.
  - **Automated/AI roles** are capped at Create and never receive a decision right.
  - **Four-eyes rule.** `PublishRefusal` refuses:
    - a publisher who is not a person;
    - the author;
    - an increase while the author or the publisher is assigned to the role (`self_elevation`);
    - an increase beyond the publisher's own permissions.
  - **Author ceiling.** A draft may add only permissions its author holds.
- **Persistence** `backend/Poseidon.Persistence/TenantRoles.cs` and migration `20261207164541_TenantRoleGovernance`:
  - Three tables:
    - `identity.TenantRoles` (code unique per tenant, never reused or deleted);
    - `identity.TenantRoleRevisions` (Draft / Published / Superseded / Discarded; at most one Draft and one Published per role);
    - `identity.TenantRoleAssignments` (Active → Removed once).
  - CHECK constraints:
    - publisher ≠ author;
    - a synthetic role is never published.
  - The storage guard rejects:
    - content changes after publication;
    - backward pointer moves;
    - deletes.
  - Tenant query filters apply to all three tables.
  - Audit projections carry before/after levels, revision, state and permission count. The reason text is withheld. The content hash is a revision reference.
- **Effective permissions** are computed on the server (`MembershipStateReader` → `TenantRoleStorage.EffectivePermissionsAsync` → `ActorResolver.Provisioned`):
  - Formula: the membership grant ∪ the published revision permissions of the member's active role assignments, filtered by the closed allow-list.
  - The permission snapshot is recomputed at publication. Reading re-checks module and level and the automated cap.
  - Roles add rights within the member's existing scope and never widen tenant or vessel scope.
  - Operator-configured identities are never widened, because assignment is limited to admin-provisioned memberships.
- **API** (`backend/Poseidon.Api/TenantRoleEndpoints.cs`, a partial of `MembershipEndpoints`):
  - Reads:
    - `GET /api/v1/access/roles`;
    - `GET /api/v1/access/roles/{id}`;
    - `GET /api/v1/access/me`;
    - `GET /api/v1/memberships/{id}/tenant-roles`.
  - Commands use CSRF, Idempotency-Key, SERIALIZABLE and receipts:
    - create (POST `access/roles`);
    - draft save (PUT `…/draft`, expectedVersion);
    - revise/rollback (POST `…/revisions`);
    - publish (POST `…/publish`, expectedVersion, revision and the reviewed `contentHash`);
    - discard;
    - assign (POST `memberships/{id}/tenant-roles`);
    - unassign (POST `…/{assignmentId}/remove`).
  - Permissions:
    - `role.draft`: create, save, revise and discard; added to the tenant-admin bundle;
    - `role.publish`: a decision authority, never bundled;
    - assignment uses `membership.manage`, the same rules as grant edits (not one's own, not configuration-managed), plus the rule that the administrator holds every role permission.
  - SecurityEventCodes added. S1 scope contract: +7 critical operations. Endpoint profiles: +11. OpenAPI and `api.d.ts` regenerated.
- **UI** (`frontend/src/product/AccessRoleEditor.tsx`, `access-roles-api.ts`): the `/app/permission-matrix` tab is now the editor.
  - Grid: company roles and read-only system roles × 11 modules.
  - "+ New role", with code, name, an automated flag (Approve/Manage disabled), a level radio group per module showing its exact server permissions as support detail, and a reason.
  - Side panel:
    - the draft's levels;
    - a diff against the version in force (modules and permission counts);
    - Publish only when the server reports no refusal; otherwise the plain-language refusal is shown;
    - revise, rollback and discard;
    - members, with assign and remove;
    - revision history;
    - "BU ROLÜN MENÜSÜ · ÖNİZLEME".
  - "Kapsam" is read-only text (see open decisions).
  - Users without role rights get a read-only view.
  - TR and EN copy, with English in the other 15 catalogs.
- **Seed**: `TenantRoleFixtures` creates one FICTIONAL Draft role per tenant (`SyntheticUnverified`, never published or assigned) and is wired into `--demo-fixtures`; see `docs/seed-data.md`.

## Verification (local, 07.12.2026)

| Check | Result |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 warnings, 0 errors |
| Domain tests (`-trait- Category=Integration -trait- Category=Performance`) | 2397 total, 0 failed |
| Persistence tests (same filter) | 302 total, 0 failed |
| Api tests (same filter, non-DB) | 719 total, 0 failed |
| `dotnet-ef migrations has-pending-model-changes` | No changes since the last migration |
| `py -m unittest scripts.test_s1_audit_contract` | 1 test OK |
| `py scripts/export_openapi.py`, then `npm run generate:api` | exported (853 paths, 1739 schemas); `api.d.ts` regenerated |
| `npx tsc -b` | exit 0 |
| `npm run lint` (max-warnings 0) | exit 0 |
| vitest: `AccessRoleEditor.test.tsx`, `ConfigReports.test.tsx`, `src/i18n`, `src/theme` | 16 files, 176 tests passed |
| PostgreSQL integration (`TenantRoleGovernanceTests`: four eyes, self-elevation, only the assigned member changes, tenant isolation, every new route positive; fixture add-missing) | AUTHORED, runs in CI (no local Docker) |

## Open decisions

1. **Per-role scope.** The design has a "Kapsam" selector. Tenant roles currently add rights inside the member's existing scope (company-wide or granted vessels), and the selector is shown as read-only text. Per-role vessel/company scope needs a product decision.
2. **Single-administrator assignment.** Assigning a published role is a single-administrator action (membership.manage + ceiling), like a grant edit. Source A02-005 suggests a grant request + approval (four eyes) for assignment too.
3. **Mapping for review.** The module/level mapping is a documented heuristic over permission names (`TenantRolePolicy`). The PO/security owner should review it, especially the Manage-level sensitive reads and the excluded list.
4. **Member labels.** The assignment picker lists short account ids. Person names come with the parallel user-list work and can replace them later.
5. **Configured publishers.** The UAT `role.publish` holders are the configured approval profiles (`manage.py` AUTHORITY regex `.publish$`). No profile was changed.
