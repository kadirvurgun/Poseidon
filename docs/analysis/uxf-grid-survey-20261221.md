# UXF grid survey, 21.12.2026 (UXF-06 item 4)

Source: PO UAT feedback of 21.12.2026, "tüm ekranlarda grid, detay, işlem butonları istiyorum". The product rule: every definition or list screen opens as a grid (search, filter, sort, paging) with New / View / Edit / Delete or Deactivate and a detail form.

Scope: the settings centre (`frontend/src/product/SettingsNav.tsx`, `settingsCatalog`). The following screens are left out because other UXF packages own them: tenant-configuration (with changes, rules and schedule), system-branding, integration-hub, connector-catalog, integration-mapping, integration-events and poseidon-copilot. workflow-engine was changed in this package (UXF-06) and is listed last for reference.

Method: a read of the JSX on `feature/uxf-06-usage-workflow` (base `feature/ux-feedback-20261221` @ 86fd8258). No screen was changed and no screen was run in a browser. Grid parts: `EntityGrid` (search, column filters, sort, paging 10/25/50/100, CSV, record commands), `DefinitionGrid` (EntityGrid with View built in and a side panel), `ListGrid` (EntityGrid with New and View).

"Separate page" means that View or Edit opens `/base/{id}` or `/base/{id}/edit` and not a side panel.

## Ranked by user impact

Rank 1 has the largest gap. Master data that admins edit every day ranks above read-only diagnostics.

| # | Screen | Route | Component | Opens as | Commands | Search / filter / sort / paging | Missing compared with the rule | Status |
|---|---|---|---|---|---|---|---|---|
| 1 | Suppliers | /app/suppliers | CompanyListWorkspace.tsx (CompanyListGrid) | EntityGrid (client) with notes about the approval process | New, Edit, Delete | all | No View. New and Edit both open the editor for the whole list, not a form for the chosen record. The sibling screens (ports, PTW work types) have a form per record. Every change is a list draft that waits for approval. | CLOSED in UXF-07: one form per supplier with View / New / Edit / Delete in a side panel; versions in their own panel. |
| 2 | System lookups | /app/system-lookups | TenantDefinitionsWorkspace.tsx | DefinitionGrid with state chips | New, View, Edit (side panel) | search, chips, sort, paging | A list cannot be deleted or deactivated. Values are edited as table rows inside the panel. Every save is a draft that must be published. | CLOSED in UXF-07: Pasife al / Etkinleştir on the list row (one draft revision, published by another person). |
| 3 | Dynamic fields | /app/dynamic-fields | TenantDefinitionsWorkspace.tsx | DefinitionGrid | View, Edit | yes | No New, no Delete or Deactivate. | CLOSED in UXF-07: New field (opens the form draft with one empty field); Pasife al / Etkinleştir for a form's added fields. |
| 4 | Companies | /app/companies | CompaniesWorkspace.tsx | EntityGrid (server) | View, Edit, Deactivate/Activate with a reason | all | No New: the `new` route shows "not found". Detail and edit are separate pages. No Delete, which is deliberate and stated on the screen. | CLOSED in UXF-07: New opens the company form; the saved draft company opens next. |
| 5 | Identity admin | /app/identity-admin | identity/IdentityAdminWorkspace.tsx | A text card with a link to user-admin | The groups, titles and providers sub-pages have New/View/Edit/Delete and Retire/Activate (providers also Test). The policy sub-page is a single form. | yes, on the sub-page grids | The page does not open on a grid. The useful grids are in sub-pages, and the roles sub-page is only a link. | CLOSED in UXF-07: opens on the groups grid; users moved to ?tab=users. |
| 6 | Permission matrix | /app/permission-matrix | AccessMatrixWorkspace.tsx, AccessRoleEditor.tsx | DefinitionGrid of roles | New, View, Edit (draft) in a side panel; publish and revise | yes | A custom role cannot be deleted or retired. | OPEN: retire of a custom role needs a new audited role command (receipt action check constraint migration, contracts); deferred. |
| 7 | Users MFA | /app/users-mfa | AccessMatrixWorkspace.tsx (SignInSecurity) | A note with links | none | none | There is no list of users with their MFA state. | CLOSED in UXF-07: grid of active users with sign-in method, second factor, account state and last sign-in (new read GET /api/v1/identity/accounts/sign-in-security). |
| 8 | Notification escalation | /app/notification-escalation | NotificationWorkspace.tsx | Vessel select, a preferences form, then a DefinitionGrid of notices | View | search, sort, paging | Escalation rules cannot be created, edited or deleted. Only personal preferences can be changed. | OPEN: escalation rules have no stored entity yet (new model, migration, endpoints); deferred. |
| 9 | Offline policy settings | /app/offline-policy-settings | OfflinePolicySettingsWorkspace.tsx | EntityGrid of modules (no selection) | "Propose" (a form on its own page); Approve/Reject/Withdraw on the pending proposal | filters, sort | No View or Edit for a row. History is a plain list. | CLOSED in UXF-09: View on the module row (read-only panel), history as a grid, proposal form and decision bar in the shared action bar. |
| 10 | Vessel registry | /app/vessel-registry | VesselRegistryWorkspace.tsx | EntityGrid (server) | New, View, Edit, Delete, Retire/Activate | all | Complete. Detail and edit are separate pages, not a side panel. | — |
| 11 | Fleet groups, vessel types | /app/fleet-groups, /app/vessel-types | ClassificationWorkspace.tsx | EntityGrid (server) | New, View, Edit, Delete, Retire/Activate | all | Complete; separate pages. | — |
| 12 | Part catalog, training types, equipment types | /app/part-catalog, /app/training-types, /app/equipment-types | PartCatalogWorkspace.tsx, TrainingTypeWorkspace.tsx, EquipmentTypeWorkspace.tsx | EntityGrid (server) | New, View, Edit, Delete, Retire/Activate | all | Complete; separate pages. | — |
| 13 | Fleet | /app/fleet | ProductApp.tsx, VesselDirectoryGrid.tsx | EntityGrid (server) | New, View, Edit, Retire | search, type filter, paging | No Delete. Detail and edit are sections inside ProductApp. | — |
| 14 | Competency pool | /app/competency-pool | CrewCompetenceViews.tsx | ListGrid | New, View; Edit for drafts only; Retire on the record page | all | Every action opens a separate page. No Delete. | — |
| 15 | Ports, PTW work types, required certificates | /app/ports, /app/ptw-work-types, /app/required-certificates | CompanyListWorkspace.tsx (CompanyEntryGrid) | DefinitionGrid (client) | New, View, Edit, Delete in a side-panel form, plus Versions | all | No Deactivate. A change is a list draft that waits for approval, so it does not take effect at once. The page should say this in one plain sentence. | — |
| 16 | User admin | /app/user-admin | UserAdminWorkspace.tsx | DefinitionGrid (server) with its own filter form | New (side panel), View, Edit (grant), Suspend/Resume | search, status and group filters, previous/next paging | No CSV export and no page-size choice. No Delete, which is deliberate (suspend instead). | CLOSED in UXF-09: EntityGrid in server mode (server count, page size 10-100 in the address, CSV of every matching member without sign-in e-mail); forms in the shared action bar. |
| 17 | Platform admin | /app/platform-admin | identity/PlatformAdminWorkspace.tsx | Mode form, then a DefinitionGrid of tenants | New, View, Edit (name only) in a side panel | yes | Tenants cannot be suspended or deleted here. This is left to an operator procedure. | — |
| 18 | Offline conflict center | /app/offline-conflict-center | ConflictCenterWorkspace.tsx | Two plain tables | Review per row (review pane) | state filter buttons, offset paging | Not the standard grid: no search, sort or CSV. | CLOSED in UXF-09: both lists are EntityGrids (search, sort, CSV on the page read); Review is a row command; server paging kept. |
| 19 | Role UAT | /app/role-uat | UatWorkspace.tsx | A summary table, lists and inline forms | Forms to record runs, results and findings | none | A plain table and lists. Low traffic; this is an evidence screen. | PARTLY CLOSED in UXF-09: scenario summary and runs are grids; result/finding rows with their own forms stay. |
| 20 | Pilot gate | /app/pilot-gate | PilotGateWorkspace.tsx | A gate table, a list and a Go/No-Go form | Forms to record decisions | none | A plain table. Mostly read; this is a decision screen. | CLOSED in UXF-09: gate table and decisions are grids; the Go/No-Go form is unchanged. |
| 21 | User groups | /app/user-groups | AccessMatrixWorkspace.tsx (Groups) | DefinitionGrid | View (read only) | yes | Read only by design: these are fixed system groups. Editable groups are on the identity-admin groups sub-page, and a link to it would help. | CLOSED in UXF-09: link to the identity-admin groups grid. |
| 22 | Excel migration | /app/excel-migration/{vessel} (opened from /app/fleet) | ImportWorkspace.tsx | An import wizard and a history list | none | none | A wizard by design. Import history could be a grid. | CLOSED in UXF-09: import history is a grid with View. |
| 23 | Audit | /app/audit | AuditWorkspace.tsx | A server filter form, then EntityGrid | View | form filters, cursor paging, no column sort | Read only by design; acceptable. | — |
| 24 | System health, regulatory AI governance, setup checklist | /app/system-health, /app/regulatory-ai-governance, /app/setup-checklist | SystemHealthWorkspace.tsx, CommandDashboardWorkspace.tsx, SetupChecklistWorkspace.tsx | Cards, a dashboard, a step list | none | vessel select or none | Read-only diagnostics or guides by design. No grid needed. | — |
| — | Workflow and approvals (this package) | /app/workflow-engine | WorkflowWorkspace.tsx, WorkflowPendingGrid.tsx | EntityGrid of pending approvals; a DefinitionGrid of definitions under ?tab=definitions | Pending: View (opens the record). Definitions: New, View, Edit, Delete (first draft) or Deactivate | all | Done in UXF-06. | Done in UXF-06. |

## Suggested next packages

The order follows the ranking above.

1. Suppliers: a form per record and a View, as on the sibling list screens.
2. System lookups and dynamic fields: New for fields, Deactivate for lists and fields.
3. Companies: a New command.
4. Identity admin should open on its groups grid. Permission matrix needs retire for custom roles, and Users MFA needs a grid of users with their MFA state.
5. Notification escalation: a grid of escalation rules with New/Edit/Deactivate.
6. A shared side-panel detail for the master-data EntityGrid screens (ranks 10 to 14), so View and Edit stay beside the list.

Verification state: AUTHORED_UNVERIFIED. This is a code survey; no screen was run in a browser.
