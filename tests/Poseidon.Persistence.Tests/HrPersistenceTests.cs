using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Poseidon.Persistence.Seeding;
using Testcontainers.PostgreSql;
using Xunit;

namespace Poseidon.Persistence.Tests;

public sealed class HrPostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:18.6").Build();
    public SeedData Data { get; private set; } = null!;
    public string Connection => postgres.GetConnectionString();
    public PoseidonDbContext Db(Guid? tenant = null, string actor = "synthetic-hr-author") =>
        new(SeedImporter.Options(Connection), tenant ?? Data.Tenants[0].Id, new(actor, "User", "hr-5201-test"));
    public PoseidonDbContext Import() => new(SeedImporter.Options(Connection), Guid.Empty, ActorContext.SeedImport(), true);
    public async ValueTask InitializeAsync()
    {
        await postgres.StartAsync(); Data = SeedValidationTests.Demo();
        await using var db = Import(); await db.Database.MigrateAsync(); await SeedImporter.ImportAsync(db, Data);
    }
    public async ValueTask DisposeAsync() => await postgres.DisposeAsync();
}

// PLAN-1511-5201 on real PostgreSQL: single company/person master, tenant isolation, race backstops, append-only history.
[Trait("Category", "Integration")]
[Trait("Requirement", "PLAN-1511-5201")]
public sealed class HrPersistenceTests(HrPostgresFixture fixture) : IClassFixture<HrPostgresFixture>
{
    private CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTimeOffset T0 = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private Company SeedCompany => fixture.Data.Companies[0];
    private Vessel SeedVessel => fixture.Data.Vessels.First(v => v.TenantId == fixture.Data.Tenants[0].Id);

    private async Task Sql(string sql)
    {
        await using var connection = new NpgsqlConnection(fixture.Connection); await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection); await command.ExecuteNonQueryAsync(Ct);
    }

    [Fact]
    public async Task Migration_extends_existing_companies_and_persons_in_place_without_inventing_values()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:18.6").Build();
        await postgres.StartAsync(Ct);
        await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty, ActorContext.SeedImport(), true);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261117090000_FleetCatalogDraftFoundation", Ct);
        var (tenant, company, person) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await using (var connection = new NpgsqlConnection(postgres.GetConnectionString()))
        {
            await connection.OpenAsync(Ct);
            // Pre-existing rows written by the previous schema (controlled migration fixture, not a business write).
            await using var insert = new NpgsqlCommand($"""
                INSERT INTO core."Tenants" ("Id","Code","Name") VALUES ('{tenant}','LEGACY-T','Legacy tenant');
                INSERT INTO core."Companies" ("TenantId","Id","Code","Name") VALUES ('{tenant}','{company}','LEGACY-CO','Legacy display name');
                INSERT INTO crew."Persons" ("TenantId","Id","IdentityStorageState","IdentityRevision","EmploymentState","Provenance")
                  VALUES ('{tenant}','{person}','LegacyUnavailable',0,'Unknown','UserDeclaredUnverified');
                """, connection);
            await insert.ExecuteNonQueryAsync(Ct);
        }
        await migrator.MigrateAsync(null, Ct);
        db.ChangeTracker.Clear();
        var row = await db.Companies.AsNoTracking().SingleAsync(x => x.Id == company, Ct);
        // Same id (companyId == legalEntityId), same code/name; unknown legal values stay unknown and the entity is an incomplete Draft.
        Assert.Equal(("LEGACY-CO", "Legacy display name", tenant), (row.Code, row.Name, row.TenantId));
        Assert.Equal("Draft", row.LegalEntityStatus); Assert.Equal(0, row.LegalEntityRevision);
        Assert.Null(row.LegalName); Assert.Null(row.CountryCode); Assert.Null(row.HrTimeZone); Assert.Null(row.BaseLocale); Assert.Null(row.EffectiveFrom);
        var p = await db.Persons.AsNoTracking().SingleAsync(x => x.Id == person, Ct);
        Assert.Equal(("Unknown", "Draft", 0L), (p.PersonType, p.MasterState, p.MasterRevision));
        Assert.Empty(await db.LegalEntityFieldRevisions.ToArrayAsync(Ct));
        Assert.Empty(await db.Employments.ToArrayAsync(Ct));
    }

    // Departments existed before the author list. Creator and last editor become the authors; no other value changes.
    [Fact]
    public async Task Migration_gives_existing_departments_their_recorded_authors()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:18.6").Build(); await postgres.StartAsync(Ct);
        await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty, ActorContext.SeedImport(), true);
        var migrator = db.GetService<IMigrator>(); await migrator.MigrateAsync("20261204082014_ManagementReview", Ct);
        var (tenant, company) = (Guid.NewGuid(), Guid.NewGuid());
        await using (var connection = new NpgsqlConnection(postgres.GetConnectionString()))
        {
            await connection.OpenAsync(Ct);
            // Rows of the previous schema (controlled migration fixture, not a business write).
            await using var insert = new NpgsqlCommand($"""
                INSERT INTO core."Tenants" ("Id","Code","Name") VALUES ('{tenant}','LEGACY-T','Legacy tenant');
                INSERT INTO core."Companies" ("TenantId","Id","Code","Name") VALUES ('{tenant}','{company}','LEGACY-CO','Legacy display name');
                INSERT INTO hr."Departments" ("TenantId","Id","LegalEntityId","Code","Name","State","EffectiveFrom","CreatedBy","CreatedAt","PreparedBy","ApprovedBy","ApprovedAt","Revision") VALUES
                  ('{tenant}',gen_random_uuid(),'{company}','ONE','FICTIONAL one','Draft',NULL,'a',now(),'a',NULL,NULL,1),
                  ('{tenant}',gen_random_uuid(),'{company}','TWO','FICTIONAL two','Active',now(),'a',now(),'b','c',now(),3);
                """, connection);
            await insert.ExecuteNonQueryAsync(Ct);
        }
        await migrator.MigrateAsync(null, Ct); db.ChangeTracker.Clear();
        var rows = await db.HrDepartments.AsNoTracking().Where(x => x.TenantId == tenant).OrderBy(x => x.Code).ToArrayAsync(Ct);
        Assert.Equal(["a"], rows[0].Authors); Assert.Equal(["a", "b"], rows[1].Authors); Assert.Equal(("Active", "c", 3L), (rows[1].State, rows[1].ApprovedBy, rows[1].Revision));
        // Down and up again keep the rows and the handover rule.
        await migrator.MigrateAsync("20261204082014_ManagementReview", Ct); await migrator.MigrateAsync(null, Ct);
        Assert.Equal(2, await db.HrDepartments.AsNoTracking().CountAsync(x => x.TenantId == tenant, Ct));
    }

    [Fact]
    public async Task Active_legal_entity_requires_complete_values_at_database_level()
    {
        var id = Guid.NewGuid();
        await using var db = fixture.Db();
        db.Companies.Add(new Company { TenantId = db.TenantId, Id = id, Code = "HR-DB-" + id.ToString("N")[..6], Name = "Synthetic", LegalEntityStatus = "Active" });
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        Assert.Equal("23514", PostgresFailure.Provider(error)?.SqlState);
    }

    [Fact]
    public async Task Seed_is_idempotent_unverified_and_contains_no_approved_or_actual_records()
    {
        await using (var again = fixture.Import()) await SeedImporter.ImportAsync(again, fixture.Data, Ct);
        await using var db = fixture.Import();
        Assert.Equal(fixture.Data.Companies.Length, await db.LegalEntityRoles.CountAsync(x => x.Role == "Employer" && x.SourceKind == "Synthetic", Ct));
        Assert.Equal(fixture.Data.Vessels.Length, await db.Employments.CountAsync(x => x.EmployeeNo.StartsWith("SYN-"), Ct));
        var seeded = await db.Employments.Where(x => x.EmployeeNo.StartsWith("SYN-")).ToArrayAsync(Ct);
        Assert.All(seeded, e => Assert.Equal("Draft", e.State));
        var ids = seeded.Select(x => x.Id).ToArray();
        var plans = await db.HrAssignments.Where(x => ids.Contains(x.EmploymentId)).ToArrayAsync(Ct);
        Assert.Equal(fixture.Data.Vessels.Length, plans.Length);
        Assert.All(plans, a => { Assert.Equal("Planned", a.State); Assert.Null(a.ApprovedBy); });
        Assert.All(await db.LegalEntityRoles.ToArrayAsync(Ct), r => Assert.Equal("Unverified", r.VerificationState));
        Assert.All(await db.Persons.ToArrayAsync(Ct), p => Assert.NotEqual("Verified", p.MasterState));
        Assert.Empty(await db.HrActualEvents.Where(x => x.SourceSystem.StartsWith("SYN")).ToArrayAsync(Ct));
        // SCREENS-HR-LEAVE: only drafts are seeded; no submitted or approved leave, no balance and no absence.
        Assert.All(await db.HrLeaveTypes.Where(x => x.Code.StartsWith("SYN")).ToArrayAsync(Ct), x => Assert.Equal("Draft", x.State));
        // SCREENS-HR-SHIFT: one draft template per company; no approval, roster, assigned person or attendance.
        Assert.All(await db.HrShiftTemplates.Where(x => x.Code == "SYN-SHIFT").ToArrayAsync(Ct), x => { Assert.Equal("Draft", x.State); Assert.Null(x.ApprovedBy); });
        Assert.False(await db.HrShiftAssignments.AnyAsync(x => ids.Contains(x.EmploymentId), Ct)); Assert.False(await db.HrShiftAttendances.AnyAsync(x => ids.Contains(x.EmploymentId), Ct));
        var leave = await db.HrLeaveRequests.Where(x => ids.Contains(x.EmploymentId)).ToArrayAsync(Ct);
        Assert.Equal(fixture.Data.Vessels.Length, leave.Length); Assert.All(leave, x => Assert.Equal("Draft", x.State));
        Assert.False(await db.HrLeaveBalanceEntries.AnyAsync(x => ids.Contains(x.EmploymentId), Ct)); Assert.False(await db.HrAbsences.AnyAsync(x => ids.Contains(x.EmploymentId), Ct));
        // SCREENS-HR-CONTRACT: only drafts without a document; no approval, exit plan or transfer is seeded.
        Assert.All(await db.HrContractTypes.Where(x => x.Code.StartsWith("SYN")).ToArrayAsync(Ct), x => { Assert.Equal("Draft", x.State); Assert.Null(x.NoticeDays); });
        var contracts = await db.HrContracts.Where(x => ids.Contains(x.EmploymentId)).ToArrayAsync(Ct);
        Assert.Equal(fixture.Data.Vessels.Length, contracts.Length); Assert.All(contracts, x => Assert.Equal(("Draft", "NotProvided"), (x.State, x.EvidenceState)));
        Assert.False(await db.HrExitPlans.AnyAsync(x => ids.Contains(x.EmploymentId), Ct)); Assert.False(await db.HrTransfers.AnyAsync(x => ids.Contains(x.SourceEmploymentId), Ct));
    }

    [Fact]
    public async Task Tenant_filters_hide_other_tenant_rows_and_cross_tenant_writes_are_rejected()
    {
        var other = fixture.Data.Tenants[1].Id;
        await using var db = fixture.Db(other);
        Assert.False(await db.Companies.AnyAsync(x => x.Id == SeedCompany.Id, Ct));
        Assert.False(await db.Employments.AnyAsync(x => x.LegalEntityId == SeedCompany.Id, Ct));
        Assert.False(await db.LegalEntityIdentifiers.AnyAsync(x => x.LegalEntityId == SeedCompany.Id, Ct));
        db.LegalEntityRoles.Add(new LegalEntityRole { TenantId = fixture.Data.Tenants[0].Id, Id = Guid.NewGuid(), LegalEntityId = SeedCompany.Id,
            Role = "Employer", EffectiveFrom = T0, SourceKind = "UserDeclared", CreatedBy = "x", CreatedAt = T0 });
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => db.SaveChangesAsync(Ct));
        // A same-tenant reference to a foreign-tenant company cannot be expressed: the composite FK includes TenantId.
        await using var own = fixture.Db(other);
        own.LegalEntityRoles.Add(new LegalEntityRole { TenantId = other, Id = Guid.NewGuid(), LegalEntityId = SeedCompany.Id,
            Role = "Employer", EffectiveFrom = T0, SourceKind = "UserDeclared", CreatedBy = "x", CreatedAt = T0 });
        var fk = await Assert.ThrowsAsync<DbUpdateException>(() => own.SaveChangesAsync(Ct));
        Assert.Equal("23503", PostgresFailure.Provider(fk)?.SqlState);
    }

    [Fact]
    public async Task Database_exclusion_constraints_block_overlapping_operator_employee_number_and_approved_occupancy()
    {
        var tenant = fixture.Data.Tenants[0].Id;
        var company = Guid.NewGuid(); var other = Guid.NewGuid();
        await using (var db = fixture.Db())
        {
            db.Companies.Add(new Company { TenantId = tenant, Id = company, Code = "HR-EX-" + company.ToString("N")[..6], Name = "Synthetic A" });
            db.Companies.Add(new Company { TenantId = tenant, Id = other, Code = "HR-EX-" + other.ToString("N")[..6], Name = "Synthetic B" });
            await db.SaveChangesAsync(Ct);
        }
        // A vessel without other operator rows keeps this test independent of other test classes.
        var vessel = Guid.NewGuid();
        await using (var db = fixture.Db()) { db.Vessels.Add(new Vessel { TenantId = tenant, Id = vessel, CompanyId = company, Code = "HR-V-" + vessel.ToString("N")[..6], Name = "Synthetic vessel", Kind = VesselKind.Ship }); await db.SaveChangesAsync(Ct); }
        LegalEntityRole Operator(Guid entity, int from, int? to) => new() { TenantId = tenant, Id = Guid.NewGuid(), LegalEntityId = entity, Role = "Operator",
            VesselId = vessel, EffectiveFrom = T0.AddDays(from), EffectiveTo = to is { } d ? T0.AddDays(d) : null, SourceKind = "UserDeclared", CreatedBy = "x", CreatedAt = T0 };
        await using (var db = fixture.Db()) { db.LegalEntityRoles.Add(Operator(company, 0, 100)); await db.SaveChangesAsync(Ct); }
        await using (var db = fixture.Db())
        {
            db.LegalEntityRoles.Add(Operator(other, 50, null));
            Assert.Equal("23P01", PostgresFailure.Provider(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct)))?.SqlState);
        }
        await using (var db = fixture.Db()) { db.LegalEntityRoles.Add(Operator(other, 100, null)); await db.SaveChangesAsync(Ct); }

        Employment Employment(string number, int from, int? to, string state = "Draft") => new() { TenantId = tenant, Id = Guid.NewGuid(), PersonId = SeedVessel.Id,
            LegalEntityId = company, EmployeeNo = number, EmploymentType = "Employee", StartAt = T0.AddDays(from), EndAt = to is { } d ? T0.AddDays(d) : null,
            State = state, CreatedBy = "creator", CreatedAt = T0 };
        var first = Employment("EX-1", 0, 365);
        await using (var db = fixture.Db()) { db.Employments.Add(first); await db.SaveChangesAsync(Ct); }
        await using (var db = fixture.Db())
        {
            db.Employments.Add(Employment("EX-1", 100, null));
            Assert.Equal("23P01", PostgresFailure.Provider(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct)))?.SqlState);
        }
        await using (var db = fixture.Db()) { db.Employments.Add(Employment("EX-1", 365, null)); db.Employments.Add(Employment("EX-1", 10, 20, "Cancelled")); await db.SaveChangesAsync(Ct); }

        HrAssignment Plan(int from, int to, string state) => new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = first.Id, PersonId = first.PersonId,
            LegalEntityId = company, Kind = "Vessel", VesselId = vessel, PlannedFrom = T0.AddDays(from), PlannedTo = T0.AddDays(to), PlannedZoneId = "UTC",
            State = state, PlannedBy = "planner", PlannedAt = T0, ApprovedBy = state == "Approved" ? "approver" : null, ApprovedAt = state == "Approved" ? T0 : null };
        await using (var db = fixture.Db())
        {
            // Plan alternatives may overlap; approved occupancy may not.
            db.HrAssignments.AddRange(Plan(0, 30, "Approved"), Plan(10, 40, "Planned"), Plan(15, 45, "Planned"));
            await db.SaveChangesAsync(Ct);
        }
        await using (var db = fixture.Db())
        {
            db.HrAssignments.Add(Plan(20, 50, "Approved"));
            Assert.Equal("23P01", PostgresFailure.Provider(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct)))?.SqlState);
        }
        await using (var db = fixture.Db())
        {
            // The planner cannot be the approver, even below the API.
            var self = Plan(60, 70, "Approved"); self.ApprovedBy = self.PlannedBy;
            db.HrAssignments.Add(self);
            Assert.Equal("23514", PostgresFailure.Provider(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct)))?.SqlState);
        }
    }

    [Fact]
    public async Task Field_revisions_and_actual_facts_are_append_only_in_context_and_database()
    {
        await using (var db = fixture.Db())
        {
            db.LegalEntityFieldRevisions.Add(new LegalEntityFieldRevision { TenantId = db.TenantId, LegalEntityId = SeedCompany.Id, Revision = 9001,
                Field = "LegalName", Value = "Synthetic Legal Name", SourceKind = "UserDeclared", ActorId = "synthetic-hr-author", RecordedAt = T0 });
            await db.SaveChangesAsync(Ct);
            var audit = await db.AuditEvents.Where(x => x.EntityType == nameof(LegalEntityFieldRevision) && x.ResourceId == SeedCompany.Id).ToArrayAsync(Ct);
            Assert.NotEmpty(audit);
            Assert.All(audit, x => Assert.DoesNotContain("Synthetic Legal Name", x.ChangeSummary));
        }
        await using (var db = fixture.Db())
        {
            var row = await db.LegalEntityFieldRevisions.SingleAsync(x => x.Revision == 9001, Ct);
            row.Value = "Tampered";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        }
        foreach (var sql in new[] { "UPDATE hr.\"LegalEntityFieldRevisions\" SET \"Value\"='x'", "DELETE FROM hr.\"LegalEntityFieldRevisions\"",
            "TRUNCATE hr.\"LegalEntityFieldRevisions\"", "DELETE FROM hr.\"ActualEvents\"", "UPDATE hr.\"PersonFieldRevisions\" SET \"Value\"='x'" })
            Assert.Equal("55000", (await Assert.ThrowsAsync<PostgresException>(() => Sql(sql))).SqlState);
    }

    // QA follow-up: reasons are retained as append-only state-change rows and withheld from audit summaries (52.01 paragraph:50).
    [Fact]
    public async Task State_changes_keep_reasons_append_only_and_out_of_audit_summaries()
    {
        const string reason = "Synthetic retirement reason 5201";
        var id = Guid.NewGuid();
        await using (var db = fixture.Db())
        {
            db.HrStateChanges.Add(new HrStateChange { TenantId = db.TenantId, Id = id, LegalEntityId = SeedCompany.Id, SubjectKind = "LegalEntityIdentifier",
                SubjectId = Guid.NewGuid(), FromState = "Current", ToState = "Retired", Reason = reason, ActorId = "synthetic-hr-author", RecordedAt = T0 });
            db.LegalEntityFieldRevisions.Add(new LegalEntityFieldRevision { TenantId = db.TenantId, LegalEntityId = SeedCompany.Id, Revision = 9101,
                Field = "CountryCode", Value = "TR", SourceKind = "UserDeclared", Reason = reason, ActorId = "synthetic-hr-author", RecordedAt = T0 });
            await db.SaveChangesAsync(Ct);
            var audit = await db.AuditEvents.Where(x => (x.EntityType == nameof(HrStateChange) || x.EntityType == nameof(LegalEntityFieldRevision)) && x.ResourceId == SeedCompany.Id).ToArrayAsync(Ct);
            Assert.Contains(audit, x => x.EntityType == nameof(HrStateChange));
            Assert.All(audit, x => { Assert.DoesNotContain(reason, x.ChangeSummary); Assert.Contains("ValuesWithheld", x.ChangeSummary); });
        }
        await using (var db = fixture.Db())
        {
            var row = await db.HrStateChanges.SingleAsync(x => x.Id == id, Ct);
            row.Reason = "Tampered";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        }
        await using (var other = fixture.Db(fixture.Data.Tenants[1].Id)) Assert.False(await other.HrStateChanges.AnyAsync(x => x.Id == id, Ct));
        foreach (var sql in new[] { "UPDATE hr.\"StateChanges\" SET \"Reason\"='x'", "DELETE FROM hr.\"StateChanges\"", "TRUNCATE hr.\"StateChanges\"" })
            Assert.Equal("55000", (await Assert.ThrowsAsync<PostgresException>(() => Sql(sql))).SqlState);
        // An empty reason is rejected below the API as well.
        await using (var db = fixture.Db())
        {
            db.HrStateChanges.Add(new HrStateChange { TenantId = db.TenantId, Id = Guid.NewGuid(), LegalEntityId = SeedCompany.Id, SubjectKind = "Employment",
                SubjectId = Guid.NewGuid(), FromState = "Draft", ToState = "Active", Reason = "  ", ActorId = "x", RecordedAt = T0 });
            Assert.Equal("23514", PostgresFailure.Provider(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct)))?.SqlState);
        }
    }

    [Fact]
    public async Task Cancelled_roles_are_retained_terminal_independent_and_excluded_from_cardinality()
    {
        var tenant = fixture.Data.Tenants[0].Id;
        var (company, other, vessel) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await using (var db = fixture.Db())
        {
            db.Companies.Add(new Company { TenantId = tenant, Id = company, Code = "HR-CX-" + company.ToString("N")[..6], Name = "Synthetic C" });
            db.Companies.Add(new Company { TenantId = tenant, Id = other, Code = "HR-CX-" + other.ToString("N")[..6], Name = "Synthetic D" });
            db.Vessels.Add(new Vessel { TenantId = tenant, Id = vessel, CompanyId = company, Code = "HR-CV-" + vessel.ToString("N")[..6], Name = "Synthetic vessel", Kind = VesselKind.Ship });
            await db.SaveChangesAsync(Ct);
        }
        var mistaken = new LegalEntityRole { TenantId = tenant, Id = Guid.NewGuid(), LegalEntityId = company, Role = "Operator", VesselId = vessel,
            EffectiveFrom = T0, SourceKind = "UserDeclared", CreatedBy = "author", CreatedAt = T0 };
        await using (var db = fixture.Db()) { db.LegalEntityRoles.Add(mistaken); await db.SaveChangesAsync(Ct); }
        // The creator cannot cancel their own relation, even below the API.
        await using (var db = fixture.Db())
        {
            var row = await db.LegalEntityRoles.SingleAsync(x => x.Id == mistaken.Id, Ct);
            (row.State, row.CancelledBy, row.CancelledAt) = ("Cancelled", "author", T0);
            Assert.Equal("23514", PostgresFailure.Provider(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct)))?.SqlState);
        }
        await using (var db = fixture.Db())
        {
            var row = await db.LegalEntityRoles.SingleAsync(x => x.Id == mistaken.Id, Ct);
            (row.State, row.CancelledBy, row.CancelledAt) = ("Cancelled", "reviewer", T0);
            await db.SaveChangesAsync(Ct);
        }
        // The cancelled operator no longer blocks the correct operator for the same vessel and period.
        await using (var db = fixture.Db())
        {
            db.LegalEntityRoles.Add(new LegalEntityRole { TenantId = tenant, Id = Guid.NewGuid(), LegalEntityId = other, Role = "Operator", VesselId = vessel,
                EffectiveFrom = T0, SourceKind = "UserDeclared", CreatedBy = "author", CreatedAt = T0 });
            await db.SaveChangesAsync(Ct);
        }
        // Cancellation is terminal: the retained row cannot be reinstated.
        await using (var db = fixture.Db())
        {
            var row = await db.LegalEntityRoles.SingleAsync(x => x.Id == mistaken.Id, Ct);
            Assert.Equal("Cancelled", row.State);
            (row.State, row.CancelledBy, row.CancelledAt) = ("Recorded", null, null);
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        }
    }

    // QA follow-up: the occupancy exclusion constraint holds under truly concurrent approvals (one commits, one 23P01).
    [Fact]
    public async Task Concurrent_overlapping_approvals_are_resolved_by_the_exclusion_constraint()
    {
        var tenant = fixture.Data.Tenants[0].Id;
        var company = Guid.NewGuid();
        var person = SeedVessel.Id;
        var employment = Guid.NewGuid();
        await using (var db = fixture.Db())
        {
            db.Companies.Add(new Company { TenantId = tenant, Id = company, Code = "HR-CC-" + company.ToString("N")[..6], Name = "Synthetic E" });
            db.Employments.Add(new Employment { TenantId = tenant, Id = employment, PersonId = person, LegalEntityId = company, EmployeeNo = "CC-" + employment.ToString("N")[..8],
                EmploymentType = "Employee", StartAt = T0.AddYears(5), CreatedBy = "creator", CreatedAt = T0 });
            await db.SaveChangesAsync(Ct);
        }
        HrAssignment Approved(int from, int to) => new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = person, LegalEntityId = company,
            Kind = "Shore", PlannedFrom = T0.AddYears(5).AddDays(from), PlannedTo = T0.AddYears(5).AddDays(to), PlannedZoneId = "UTC", State = "Approved",
            PlannedBy = "planner", PlannedAt = T0, ApprovedBy = "approver", ApprovedAt = T0 };
        // Both transactions insert before either commits; the barrier makes the overlap genuinely concurrent.
        using var barrier = new Barrier(2);
        async Task<string?> Approve(HrAssignment plan)
        {
            await using var db = fixture.Db();
            await using var tx = await db.Database.BeginTransactionAsync(Ct);
            await db.Database.ExecuteSqlRawAsync("SELECT 1", Ct);
            barrier.SignalAndWait(TimeSpan.FromSeconds(30), Ct);
            try
            {
                db.HrAssignments.Add(plan);
                await db.SaveChangesAsync(Ct);
                await tx.CommitAsync(Ct);
                return null;
            }
            catch (Exception error) when (PostgresFailure.IsDatabase(error)) { return PostgresFailure.Provider(error)?.SqlState; }
        }
        var results = await Task.WhenAll(Task.Run(() => Approve(Approved(0, 30)), Ct), Task.Run(() => Approve(Approved(10, 40)), Ct));
        Assert.Single(results, x => x == null);
        // The loser is rejected by the exclusion constraint itself (23P01), or — when both index insertions land before
        // either conflict check — PostgreSQL breaks the mutual wait as a deadlock (40P01). Either way it is aborted and
        // the API maps it to 409; no other outcome (and never a second approval) is acceptable.
        Assert.Single(results, x => x is "23P01" or "40P01");
        await using var check = fixture.Db();
        Assert.Equal(1, await check.HrAssignments.CountAsync(x => x.EmploymentId == employment && x.State == "Approved", Ct));
    }

    [Fact]
    public async Task Plan_values_and_identity_are_immutable_and_history_is_never_deleted()
    {
        await using var db = fixture.Db();
        var plan = await db.HrAssignments.FirstAsync(Ct);
        plan.PlannedTo = plan.PlannedTo.AddDays(1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        db.ChangeTracker.Clear();
        var employment = await db.Employments.FirstAsync(Ct);
        db.Employments.Remove(employment);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
    }

    // SCREENS-HR: code, company and approval are fixed; the parent must belong to the same legal entity by key.
    [Fact]
    public async Task Department_guards_hold_below_the_api()
    {
        await using var db = fixture.Db();
        HrDepartment Unit(string code, Guid? parent = null, Guid? entity = null) => new() { TenantId = SeedCompany.TenantId, Id = Guid.NewGuid(), LegalEntityId = entity ?? SeedCompany.Id,
            Code = code, Name = "FICTIONAL " + code, ParentId = parent, CreatedBy = "synthetic-hr-author", PreparedBy = "synthetic-hr-author", Authors = ["synthetic-hr-author"], CreatedAt = T0 };
        var root = Unit("QA-ROOT"); db.HrDepartments.Add(root); await db.SaveChangesAsync(Ct);
        root.Name = "FICTIONAL renamed draft"; await db.SaveChangesAsync(Ct);
        root.Code = "OTHER"; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct)); db.ChangeTracker.Clear();
        db.HrDepartments.Remove(await db.HrDepartments.SingleAsync(x => x.Id == root.Id, Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct)); db.ChangeTracker.Clear();

        db.HrDepartments.Add(Unit("QA-ROOT"));
        Assert.Equal("23505", PostgresFailure.Provider(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct)))?.SqlState); db.ChangeTracker.Clear();
        var company = new Company { TenantId = SeedCompany.TenantId, Id = Guid.NewGuid(), Code = "QA-ORG-2", Name = "FICTIONAL second company" };
        db.Companies.Add(company); await db.SaveChangesAsync(Ct);
        db.HrDepartments.Add(Unit("QA-FOREIGN", root.Id, company.Id));
        Assert.Equal("23503", PostgresFailure.Provider(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct)))?.SqlState); db.ChangeTracker.Clear();

        // Self-approval is refused by the database as well.
        var row = await db.HrDepartments.SingleAsync(x => x.Id == root.Id, Ct);
        (row.State, row.EffectiveFrom, row.ApprovedBy, row.ApprovedAt) = ("Active", T0, row.CreatedBy, T0);
        Assert.Equal("23514", PostgresFailure.Provider(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct)))?.SqlState); db.ChangeTracker.Clear();
        row = await db.HrDepartments.SingleAsync(x => x.Id == root.Id, Ct); row.Authors = [.. row.Authors, "synthetic-earlier-editor"]; await db.SaveChangesAsync(Ct);
        (row.State, row.EffectiveFrom, row.ApprovedBy, row.ApprovedAt) = ("Active", T0, "synthetic-earlier-editor", T0);
        Assert.Equal("23514", PostgresFailure.Provider(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct)))?.SqlState); db.ChangeTracker.Clear();
        row = await db.HrDepartments.SingleAsync(x => x.Id == root.Id, Ct);
        (row.State, row.EffectiveFrom, row.ApprovedBy, row.ApprovedAt) = ("Active", T0, "synthetic-hr-approver", T0); await db.SaveChangesAsync(Ct);
        row.Name = "FICTIONAL in-place rename"; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        db.ChangeTracker.Clear();
        Assert.DoesNotContain(await db.AuditEvents.ToArrayAsync(Ct), x => x.ChangeSummary?.Contains("FICTIONAL QA-ROOT", StringComparison.Ordinal) == true);
    }

    // SCREENS-HR-LEAVE: overlaps, separation of duties, company keys, fixed values and retention hold below the API.
    [Fact]
    public async Task Leave_and_absence_guards_hold_below_the_api()
    {
        await using var db = fixture.Db();
        var tenant = SeedCompany.TenantId; var start = T0.AddYears(8);
        var company = new Company { TenantId = tenant, Id = Guid.NewGuid(), Code = "HR-LV-" + Guid.NewGuid().ToString("N")[..6], Name = "FICTIONAL leave company" };
        var employment = new Employment { TenantId = tenant, Id = Guid.NewGuid(), PersonId = SeedVessel.Id, LegalEntityId = company.Id, EmployeeNo = "LV-" + Guid.NewGuid().ToString("N")[..8],
            EmploymentType = "Employee", StartAt = start, CreatedBy = "creator", CreatedAt = T0 };
        HrLeaveType Type(Guid entity) => new() { TenantId = tenant, Id = Guid.NewGuid(), LegalEntityId = entity, Code = "QA-LV", Name = "FICTIONAL leave type", BalanceMode = "CompanyLedger", CreatedBy = "creator", CreatedAt = T0 };
        var type = Type(company.Id); var foreign = Type(SeedCompany.Id);
        db.Companies.Add(company); await db.SaveChangesAsync(Ct);
        db.Employments.Add(employment); db.HrLeaveTypes.AddRange(type, foreign); await db.SaveChangesAsync(Ct);
        HrLeaveRequest Request(int from, int to, string state = "Submitted", Guid? typeId = null) => new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment.Id,
            PersonId = employment.PersonId, LegalEntityId = company.Id, LeaveTypeId = typeId ?? type.Id, FromAt = start.AddDays(from), ToAt = start.AddDays(to), ZoneId = "UTC", State = state,
            CreatedBy = "creator", CreatedAt = T0, PreparedBy = "creator", Authors = ["creator", "earlier-editor"], SubmittedBy = state == "Draft" ? null : "creator", SubmittedAt = state == "Draft" ? null : T0 };
        async Task Refused(string sqlState, object row)
        {
            db.Add(row);
            Assert.Equal(sqlState, PostgresFailure.Provider(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct)))?.SqlState);
            db.ChangeTracker.Clear();
        }
        async Task Blocked() { await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct)); db.ChangeTracker.Clear(); }

        var request = Request(0, 10); db.HrLeaveRequests.Add(request);
        db.HrLeaveRequests.Add(Request(5, 6, "Draft")); db.HrLeaveRequests.Add(Request(10, 12)); // a draft holds nothing and periods may touch
        await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23P01", Request(9, 11));
        await Refused("23503", Request(20, 21, typeId: foreign.Id));
        var self = Request(30, 31, "Approved"); (self.DecidedBy, self.DecidedAt) = ("creator", T0);
        await Refused("23514", self);
        // Somebody who edited the draft earlier is refused as well, and the authors always hold the creator.
        var earlier = Request(30, 31, "Approved"); (earlier.DecidedBy, earlier.DecidedAt) = ("earlier-editor", T0);
        await Refused("23514", earlier);
        var lost = Request(30, 31, "Draft"); lost.Authors = ["earlier-editor"]; await Refused("23514", lost);
        await Refused("23505", Type(company.Id));
        (await db.HrLeaveRequests.SingleAsync(x => x.Id == request.Id, Ct)).ToAt = start.AddDays(9); await Blocked();
        db.HrLeaveRequests.Remove(await db.HrLeaveRequests.SingleAsync(x => x.Id == request.Id, Ct)); await Blocked();

        HrLeaveBalanceEntry Opening(string decidedBy) => new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = company.Id,
            LeaveTypeId = type.Id, Kind = "Opening", Minutes = 0, AsOf = start, SourceKind = "Document", SourceRef = "REG-1", State = "Approved", ProposedBy = "creator", ProposedAt = T0,
            DecidedBy = decidedBy, DecidedAt = T0 };
        await Refused("23514", Opening("creator"));
        db.HrLeaveBalanceEntries.Add(Opening("approver")); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23505", Opening("approver"));

        // OPEN-HR: a calculated entry names its setting of the same company, its days and what it is made of.
        HrRuleSet Rule(Guid entity, string state = "Draft", string? approvedBy = null) => new() { TenantId = tenant, Id = Guid.NewGuid(), SeriesId = Guid.NewGuid(), LegalEntityId = entity, Kind = "LeaveEntitlement",
            Code = "QA-" + Guid.NewGuid().ToString("N")[..6], Name = "FICTIONAL rule", EffectiveFrom = DateOnly.FromDateTime(start.UtcDateTime), Content = "{}", State = state, Authors = ["creator", "editor"], CreatedBy = "creator", CreatedAt = T0,
            ApprovedBy = approvedBy, ApprovedAt = approvedBy == null ? null : T0 };
        foreach (var author in new[] { "creator", "editor" }) await Refused("23514", Rule(company.Id, "Active", author));
        await Refused("23514", Rule(company.Id, "Active"));
        var rule = Rule(company.Id, "Active", "approver"); var foreignRule = Rule(SeedCompany.Id); db.HrRuleSets.AddRange(rule, foreignRule); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        (await db.HrRuleSets.SingleAsync(x => x.Id == rule.Id, Ct)).Content = "{ }"; await Blocked();
        HrLeaveBalanceEntry Accrual(Guid? ruleId, int minutes = 60, int lapsed = 40, int day = 0) => new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = company.Id,
            LeaveTypeId = type.Id, Kind = "Accrual", Minutes = minutes, AsOf = start, SourceKind = "Document", SourceRef = "REG-1", ProposedBy = "creator", ProposedAt = T0, RuleSetId = ruleId,
            PeriodFrom = DateOnly.FromDateTime(start.UtcDateTime).AddDays(day), PeriodTo = DateOnly.FromDateTime(start.UtcDateTime).AddDays(day + 1), CreditedMinutes = 100, LapsedMinutes = lapsed };
        await Refused("23514", Accrual(null)); await Refused("23514", Accrual(rule.Id, 61)); await Refused("23503", Accrual(foreignRule.Id));
        db.HrLeaveBalanceEntries.Add(Accrual(rule.Id)); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23505", Accrual(rule.Id));

        HrAbsence Absence(int from, int? to, string verifiedBy = "verifier") => new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId,
            LegalEntityId = company.Id, ActualFrom = start.AddDays(from), ActualTo = to is { } d ? start.AddDays(d) : null, ZoneId = "UTC", ReasonCategory = "NotProvided", SourceKind = "UserDeclared",
            SourceRef = "REG-2", State = "Verified", RecordedBy = "recorder", RecordedAt = T0, VerifiedBy = verifiedBy, VerifiedAt = T0 };
        await Refused("23514", Absence(0, 1, "recorder"));
        var open = Absence(0, null); db.HrAbsences.Add(open); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23P01", Absence(400, 401)); // an open absence has no end
        (await db.HrAbsences.SingleAsync(x => x.Id == open.Id, Ct)).ActualFrom = start.AddDays(1); await Blocked();

        await using var other = fixture.Db(fixture.Data.Tenants[1].Id);
        Assert.False(await other.HrLeaveRequests.AnyAsync(x => x.Id == request.Id, Ct));
        Assert.False(await other.HrAbsences.AnyAsync(x => x.Id == open.Id, Ct));
    }

    [Fact]
    public async Task Contract_exit_and_transfer_guards_hold_below_the_api()
    {
        await using var db = fixture.Db();
        var tenant = SeedCompany.TenantId; var start = T0.AddYears(9); var day = DateOnly.FromDateTime(start.UtcDateTime);
        Company Company() => new() { TenantId = tenant, Id = Guid.NewGuid(), Code = "HR-CT-" + Guid.NewGuid().ToString("N")[..6], Name = "FICTIONAL contract company" };
        Company from = Company(), to = Company();
        Employment Job(Guid company) => new() { TenantId = tenant, Id = Guid.NewGuid(), PersonId = SeedVessel.Id, LegalEntityId = company, EmployeeNo = "CT-" + Guid.NewGuid().ToString("N")[..8],
            EmploymentType = "Employee", StartAt = start, CreatedBy = "creator", CreatedAt = T0 };
        Employment job = Job(from.Id), next = Job(to.Id);
        HrContractType Type(Guid company) => new() { TenantId = tenant, Id = Guid.NewGuid(), LegalEntityId = company, Code = "QA-CT", Name = "FICTIONAL contract type", CreatedBy = "creator", CreatedAt = T0 };
        HrContractType type = Type(from.Id), foreign = Type(to.Id);
        db.Companies.AddRange(from, to); await db.SaveChangesAsync(Ct);
        db.Employments.AddRange(job, next); db.HrContractTypes.AddRange(type, foreign); await db.SaveChangesAsync(Ct);
        HrContract Contract(int first, int? last, string approver = "approver", string[]? authors = null) => new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = job.Id, PersonId = job.PersonId,
            LegalEntityId = from.Id, ContractTypeId = type.Id, Kind = "Initial", Code = "CT-" + Guid.NewGuid().ToString("N")[..8], Rank = "Primary", ValidFrom = day.AddDays(first),
            LastDay = last is { } a ? day.AddDays(a) : null, EffectiveLastDay = last is { } b ? day.AddDays(b) : null, ZoneId = "UTC", SourceKind = "Document", SourceRef = "REG-1", EvidenceState = "Verified",
            EvidenceDecidedBy = "verifier", EvidenceDecidedAt = T0, State = "Active", Authors = authors ?? ["creator"], CreatedBy = "creator", CreatedAt = T0, SubmittedBy = "creator", SubmittedAt = T0,
            ActivatedBy = approver, ActivatedAt = T0 };
        async Task Refused(string sqlState, object row)
        {
            db.Add(row);
            Assert.Equal(sqlState, PostgresFailure.Provider(await Assert.ThrowsAnyAsync<Exception>(() => db.SaveChangesAsync(Ct)))?.SqlState);
            db.ChangeTracker.Clear();
        }
        async Task Blocked() { await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct)); db.ChangeTracker.Clear(); }

        var contract = Contract(0, 10); var side = Contract(5, 6); side.Rank = "Secondary";
        db.HrContracts.AddRange(contract, side, Contract(11, 20)); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23P01", Contract(20, 30)); // both days count
        await Refused("23514", Contract(40, 41, "creator"));
        await Refused("23514", Contract(40, 41, "editor", ["creator", "editor"])); // an earlier editor is an author too
        var pending = Contract(40, 41); (pending.EvidenceState, pending.EvidenceDecidedBy, pending.EvidenceDecidedAt) = ("PendingVerification", null, null);
        await Refused("23514", pending);
        var other = Contract(40, 41); other.ContractTypeId = foreign.Id; await Refused("23503", other);
        (await db.HrContracts.SingleAsync(x => x.Id == contract.Id, Ct)).LastDay = day.AddDays(9); await Blocked();
        (await db.HrContracts.SingleAsync(x => x.Id == contract.Id, Ct)).Authors = ["creator", "other"]; await Blocked();
        db.HrContracts.Remove(await db.HrContracts.SingleAsync(x => x.Id == contract.Id, Ct)); await Blocked();

        HrExitPlan Plan(string state = "InReview", string? approver = null, params string[] authors) => new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = job.Id, PersonId = job.PersonId,
            LegalEntityId = from.Id, EndAt = start.AddDays(5), ReasonCode = "Other", State = state, ImpactHash = new string('a', 64), Authors = ["creator", .. authors], CreatedBy = "creator", CreatedAt = T0,
            SubmittedBy = "creator", SubmittedAt = T0, ApprovedBy = approver, ApprovedAt = approver == null ? null : T0 };
        await Refused("23514", Plan("Approved", "editor", "editor"));
        var plan = Plan(); db.HrExitPlans.Add(plan); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23505", Plan());
        (await db.HrExitPlans.SingleAsync(x => x.Id == plan.Id, Ct)).EndAt = start.AddDays(6); await Blocked();

        HrTransfer Move(string? source, string? target) => new() { TenantId = tenant, Id = Guid.NewGuid(), PersonId = job.PersonId, SourceEmploymentId = job.Id, SourceLegalEntityId = from.Id,
            TargetEmploymentId = next.Id, TargetLegalEntityId = to.Id, BoundaryAt = start.AddDays(5), ReasonCode = "Other", ChecklistRef = "CHK-1", State = target == null ? "InReview" : "Approved",
            ImpactHash = new string('a', 64), Authors = ["creator"], CreatedBy = "creator", CreatedAt = T0, SubmittedBy = "creator", SubmittedAt = T0, SourceApprovedBy = source,
            SourceApprovedAt = source == null ? null : T0, TargetApprovedBy = target, TargetApprovedAt = target == null ? null : T0 };
        await Refused("23514", Move("approver", "approver")); await Refused("23514", Move("creator", "approver"));
        var move = Move(null, null); db.HrTransfers.Add(move); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23505", Move("one", "two")); // an employment belongs to one open transfer

        await using var outside = fixture.Db(fixture.Data.Tenants[1].Id);
        Assert.False(await outside.HrContracts.AnyAsync(x => x.Id == contract.Id, Ct)); Assert.False(await outside.HrExitPlans.AnyAsync(x => x.Id == plan.Id, Ct));
        Assert.False(await outside.HrTransfers.AnyAsync(x => x.Id == move.Id, Ct));
    }

    // SCREENS-HR-SHIFT: authors never decide, plans and facts do not overlap, approved content is fixed, and only draft lines can be deleted.
    [Fact]
    public async Task Shift_plan_and_attendance_guards_hold_below_the_api()
    {
        await using var db = fixture.Db();
        var tenant = SeedCompany.TenantId; var start = T0.AddYears(9); var day = DateOnly.FromDateTime(start.UtcDateTime);
        var company = new Company { TenantId = tenant, Id = Guid.NewGuid(), Code = "HR-SH-" + Guid.NewGuid().ToString("N")[..6], Name = "FICTIONAL shift company" };
        var employment = new Employment { TenantId = tenant, Id = Guid.NewGuid(), PersonId = SeedVessel.Id, LegalEntityId = company.Id, EmployeeNo = "SH-" + Guid.NewGuid().ToString("N")[..8],
            EmploymentType = "Employee", StartAt = start, CreatedBy = "creator", CreatedAt = T0 };
        HrShiftTemplate Template(Guid entity, string? approvedBy = null) { var id = Guid.NewGuid(); return new() { TenantId = tenant, Id = id, SeriesId = id, LegalEntityId = entity, Code = "QA-" + id.ToString("N")[..8],
            Name = "FICTIONAL shift", WorkCategory = "Other", StartTime = new(8, 0), EndTime = new(16, 0), RequiredCount = 1, Authors = ["creator", "editor"], CreatedBy = "creator", CreatedAt = T0,
            State = approvedBy == null ? "Draft" : "Active", ApprovedBy = approvedBy, ApprovedAt = approvedBy == null ? null : T0 }; }
        HrShiftRoster Roster(string? publishedBy = null, int from = 0, int to = 6) { var id = Guid.NewGuid(); return new() { TenantId = tenant, Id = id, SeriesId = id, LegalEntityId = company.Id, PeriodFrom = day.AddDays(from),
            PeriodTo = day.AddDays(to), ZoneId = "UTC", Authors = ["creator", "editor"], CreatedBy = "creator", CreatedAt = T0, SubmittedBy = publishedBy == null ? null : "creator", SubmittedAt = publishedBy == null ? null : T0,
            State = publishedBy == null ? "Draft" : "Published", PublishedBy = publishedBy, PublishedAt = publishedBy == null ? null : T0 }; }
        async Task Refused(string sqlState, params object[] rows)
        {
            db.AddRange(rows);
            Assert.Equal(sqlState, PostgresFailure.Provider(await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct)))?.SqlState);
            db.ChangeTracker.Clear();
        }
        async Task Blocked() { await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct)); db.ChangeTracker.Clear(); }

        db.Companies.Add(company); await db.SaveChangesAsync(Ct);
        db.Employments.Add(employment);
        var template = Template(company.Id, "approver"); var foreign = Template(SeedCompany.Id);
        db.HrShiftTemplates.AddRange(template, foreign); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        // An earlier author who is not the last one cannot approve either.
        await Refused("23514", Template(company.Id, "creator")); await Refused("23514", Template(company.Id, "editor"));
        (await db.HrShiftTemplates.SingleAsync(x => x.Id == template.Id, Ct)).RequiredCount = 2; await Blocked();

        var published = Roster("approver"); var draft = Roster(from: 7, to: 13);
        db.HrShiftRosters.AddRange(published, draft); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23514", Roster("editor", 20, 26));
        await Refused("23P01", Roster("approver", 6, 8)); // one published plan for a unit and a day
        HrShift Shift(HrShiftRoster roster, int offset, Guid? templateId = null) => new() { TenantId = tenant, Id = Guid.NewGuid(), RosterId = roster.Id, LegalEntityId = company.Id, TemplateId = templateId ?? template.Id,
            WorkDate = day.AddDays(offset), StartAt = start.AddDays(offset).AddHours(8), EndAt = start.AddDays(offset).AddHours(16), RequiredCount = 1 };
        HrShiftAssignment Person(HrShift shift, string state, int hours = 0) { var id = Guid.NewGuid(); return new() { TenantId = tenant, Id = id, RosterId = shift.RosterId, ShiftId = shift.Id, OriginId = id, EmploymentId = employment.Id,
            PersonId = employment.PersonId, LegalEntityId = company.Id, StartAt = shift.StartAt.AddHours(hours), EndAt = shift.EndAt.AddHours(hours), State = state }; }
        var first = Shift(published, 0); var second = Shift(published, 1); var open = Shift(draft, 7);
        var confirmed = Person(first, "Confirmed"); var proposed = Person(open, "Proposed");
        db.HrShifts.AddRange(first, second, open); db.HrShiftAssignments.AddRange(confirmed, proposed); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23503", Shift(draft, 8, foreign.Id)); // another company's template
        await Refused("23505", Shift(draft, 7));
        var clash = Person(second, "Confirmed", -20); await Refused("23P01", clash); // the same person at the same time
        db.HrShiftAssignments.Remove(await db.HrShiftAssignments.SingleAsync(x => x.Id == confirmed.Id, Ct)); await Blocked();
        (await db.HrShiftAssignments.SingleAsync(x => x.Id == confirmed.Id, Ct)).StartAt = start; await Blocked();
        (await db.HrShifts.SingleAsync(x => x.Id == first.Id, Ct)).RequiredCount = 3; await Blocked();
        db.HrShiftRosters.Remove(await db.HrShiftRosters.SingleAsync(x => x.Id == draft.Id, Ct)); await Blocked();
        db.HrShiftAssignments.Remove(await db.HrShiftAssignments.SingleAsync(x => x.Id == proposed.Id, Ct));
        db.HrShifts.Remove(await db.HrShifts.SingleAsync(x => x.Id == open.Id, Ct)); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();

        HrShiftAttendance Fact(string? verifiedBy, int? hours = 8) => new() { TenantId = tenant, Id = Guid.NewGuid(), AssignmentId = confirmed.Id, OriginId = verifiedBy == null ? confirmed.OriginId : Guid.NewGuid(),
            EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = company.Id, ActualFrom = start.AddHours(8), ActualTo = hours is { } h ? start.AddHours(8 + h) : null, SourceKind = "Document",
            SourceRef = "LOG-1", State = verifiedBy == null ? "Recorded" : "Verified", Authors = ["creator", "editor"], RecordedBy = "creator", RecordedAt = T0, VerifiedBy = verifiedBy, VerifiedAt = verifiedBy == null ? null : T0 };
        await Refused("23514", Fact("creator")); await Refused("23514", Fact("editor")); await Refused("23514", Fact("verifier", null)); // an open end is never verified
        var fact = Fact("verifier"); db.HrShiftAttendances.AddRange(fact, Fact(null)); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23505", Fact(null)); // one live record for one planned assignment
        await Refused("23P01", Fact("verifier", 2));
        (await db.HrShiftAttendances.SingleAsync(x => x.Id == fact.Id, Ct)).ActualTo = start.AddHours(17); await Blocked();

        // OPEN-HR: neither the person who reported or agreed nor the linked account itself decides.
        HrShiftCase Case(string? decidedBy) => new() { TenantId = tenant, Id = Guid.NewGuid(), RosterId = published.Id, LegalEntityId = company.Id, Kind = "NoShow", AssignmentId = confirmed.Id, EmploymentId = employment.Id,
            PersonId = employment.PersonId, ReasonCode = "NotStated", State = decidedBy == null ? "Reported" : "Confirmed", Authors = ["creator"], CreatedBy = "creator", CreatedAt = T0, DecidedBy = decidedBy, DecidedAt = decidedBy == null ? null : T0 };
        await Refused("23514", Case("creator"));
        db.HrShiftCases.Add(Case(null)); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23505", Case(null)); // one open report of a kind for one assignment
        var account = Guid.NewGuid();
        HrPersonAccount Link(string? approvedBy) => new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = company.Id, AccountId = account,
            Authors = ["creator"], CreatedBy = "creator", CreatedAt = T0, State = approvedBy == null ? "Proposed" : "Active", ApprovedBy = approvedBy, ApprovedAt = approvedBy == null ? null : T0 };
        await Refused("23514", Link("creator")); await Refused("23514", Link(account.ToString()));
        var link = Link(null); db.HrPersonAccounts.Add(link); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23505", Link(null));
        (await db.HrPersonAccounts.SingleAsync(x => x.Id == link.Id, Ct)).AccountId = Guid.NewGuid(); await Blocked();

        // OPEN-HR: an approved place only receives its last day, and a started checklist keeps its subject and its setting.
        var unit = new HrDepartment { TenantId = tenant, Id = Guid.NewGuid(), LegalEntityId = company.Id, Code = "QA-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(), Name = "FICTIONAL unit", CreatedBy = "creator", CreatedAt = T0, PreparedBy = "creator", Authors = ["creator"] };
        db.HrDepartments.Add(unit); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        HrPlacement Place(string state, string? approvedBy = null, Guid? manager = null) => new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = employment.PersonId, LegalEntityId = company.Id, DepartmentId = unit.Id,
            PositionTitle = "FICTIONAL planner", DepartmentRole = "Member", ManagerEmploymentId = manager, EffectiveFrom = DateOnly.FromDateTime(start.UtcDateTime), State = state, Authors = ["creator", "editor"], CreatedBy = "creator", CreatedAt = T0,
            SubmittedBy = state == "Draft" ? null : "editor", SubmittedAt = state == "Draft" ? null : T0, ApprovedBy = approvedBy, ApprovedAt = approvedBy == null ? null : T0 };
        foreach (var author in new[] { "creator", "editor" }) await Refused("23514", Place("Approved", author));
        await Refused("23514", Place("Approved")); await Refused("23514", Place("Draft", manager: employment.Id));
        var place = Place("Approved", "approver"); db.HrPlacements.AddRange(place, Place("Draft")); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        await Refused("23505", Place("InReview")); await Refused("23505", Place("Approved", "approver"));
        (await db.HrPlacements.SingleAsync(x => x.Id == place.Id, Ct)).PositionTitle = "FICTIONAL other"; await Blocked();
        (await db.HrPlacements.SingleAsync(x => x.Id == place.Id, Ct)).EffectiveTo = place.EffectiveFrom.AddDays(3); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        var setting = new HrRuleSet { TenantId = tenant, Id = Guid.NewGuid(), SeriesId = Guid.NewGuid(), LegalEntityId = company.Id, Kind = "TransitionChecklist", Code = "QA-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(), Name = "FICTIONAL checklist",
            EffectiveFrom = place.EffectiveFrom, Content = "{}", State = "Active", Authors = ["creator"], CreatedBy = "creator", CreatedAt = T0, ApprovedBy = "approver", ApprovedAt = T0 };
        db.HrRuleSets.Add(setting); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        HrChecklist List(string process) => new() { TenantId = tenant, Id = Guid.NewGuid(), LegalEntityId = company.Id, EmploymentId = employment.Id, PersonId = employment.PersonId, Process = process, SubjectId = place.Id, RuleSetId = setting.Id,
            Steps = "[]", CreatedBy = "creator", CreatedAt = T0 };
        // The audit refuses an unknown process first; the database refuses it even without the application.
        db.HrChecklists.Add(List("Pay")); await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct)); db.ChangeTracker.Clear();
        var list = List("Placement"); db.HrChecklists.Add(list); await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        Assert.Equal("23514", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE hr."Checklists" SET "Process"='Pay' WHERE "Id"={list.Id}""", Ct))).SqlState);
        await Refused("23505", List("Placement"));
        (await db.HrChecklists.SingleAsync(x => x.Id == list.Id, Ct)).SubjectId = Guid.NewGuid(); await Blocked();

        await using var other = fixture.Db(fixture.Data.Tenants[1].Id);
        Assert.False(await other.HrShiftTemplates.AnyAsync(x => x.Id == template.Id, Ct)); Assert.False(await other.HrShiftRosters.AnyAsync(x => x.Id == published.Id, Ct));
        Assert.False(await other.HrShifts.AnyAsync(x => x.Id == first.Id, Ct)); Assert.False(await other.HrShiftAssignments.AnyAsync(x => x.Id == confirmed.Id, Ct));
        Assert.False(await other.HrShiftAttendances.AnyAsync(x => x.Id == fact.Id, Ct));
        Assert.False(await other.HrPlacements.AnyAsync(x => x.Id == place.Id, Ct)); Assert.False(await other.HrChecklists.AnyAsync(x => x.Id == list.Id, Ct));
    }
}
