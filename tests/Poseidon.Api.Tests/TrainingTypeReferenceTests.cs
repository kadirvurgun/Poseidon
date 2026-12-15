using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// MD-03 remainder: the competence matrix and the HR training plan choose a training type of the tenant catalog by id. A RESTRICT
// tenant-composite foreign key keeps a used type from being deleted (it is deactivated); a deactivated type is refused for a new
// choice (409 training_type_inactive) but stays on the rows that carry it; the backfill links only exact codes of the same tenant.
// Real host and owned PostgreSQL; synthetic FICTIONAL rows only. AUTHORED; execution DEFERRED when Docker is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private CrewCompetenceRequirementCommand TrainingRequirement(string reference, Guid? type, Guid? id = null, uint? version = null, string kind = CrewRequirementTypes.Training) =>
        new(id ?? Guid.NewGuid(), version, SeedVessel.Id, kind, reference, true, null, null, null, null, null, "ACTIVE") { TrainingTypeId = type };

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "MD-03")]
    public async Task Matrix_requirement_links_an_active_catalog_type_and_the_type_is_then_deactivated_never_deleted()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, CrewPlanningAll); await Token(client);
        var type = await CreateTrainingType(client, "MD03-LNK");
        var linked = TrainingRequirement("md03-lnk", type.Id);
        var saved = await Accepted(client, CrewBase + "/competence-matrix", linked);
        var matrix = (await client.GetFromJsonAsync<CrewCompetenceMatrix>($"/api/v1/{CrewBase}/competence-matrix", Ct))!;
        var row = matrix.Items.Single(r => r.Id == linked.Id);
        // The stored reference is the type's code; the row names the type and is Linked.
        Assert.Equal(("MD03-LNK", type.Id, "Linked"), (row.Reference, row.TrainingType!.Id, row.TrainingTypeState));

        // Refusals: a type on a certificate requirement, an unknown id, a code text that is not the type's code.
        Assert.Contains("validation_failed", await Refused(client, CrewBase + "/competence-matrix",
            TrainingRequirement("MD03-LNK", type.Id, kind: CrewRequirementTypes.Certificate), HttpStatusCode.BadRequest));
        Assert.Contains("linked_resource_unavailable", await Refused(client, CrewBase + "/competence-matrix", TrainingRequirement("MD03-X", Guid.NewGuid()), HttpStatusCode.BadRequest));
        Assert.Contains("validation_failed", await Refused(client, CrewBase + "/competence-matrix", TrainingRequirement("MD03-OTHER", type.Id), HttpStatusCode.BadRequest));

        var used = (await client.GetFromJsonAsync<TrainingTypeDto>($"/api/v1/training-types/{type.Id}", Ct))!;
        Assert.False(used.CanDelete);
        using (var inUse = await SendDelete(client, $"training-types/{type.Id}", used.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode); Assert.Equal("resource_in_use", await RegistryCode(inUse));
        }
        using var deactivate = await Send(client, $"training-types/{type.Id}/status", new { status = "Inactive", reason = "FICTIONAL superseded", expectedVersion = used.Version });
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

        // A deactivated type is not a new choice (409) but the row that carries it keeps it on edit and shows it as inactive.
        Assert.Contains("training_type_inactive", await Refused(client, CrewBase + "/competence-matrix", TrainingRequirement("MD03-LNK", type.Id), HttpStatusCode.Conflict));
        await Accepted(client, CrewBase + "/competence-matrix", linked with { ExpectedVersion = saved.Version, Mandatory = false, Reference = "MD03-LNK" });
        row = (await client.GetFromJsonAsync<CrewCompetenceMatrix>($"/api/v1/{CrewBase}/competence-matrix", Ct))!.Items.Single(r => r.Id == linked.Id);
        Assert.Equal(("Inactive", false), (row.TrainingType!.Status, row.Mandatory));

        // The database enforces the reference too: a delete outside the endpoint fails on the RESTRICT foreign key.
        await using var db = Db();
        db.TrainingTypes.Remove(await db.TrainingTypes.SingleAsync(t => t.Id == type.Id, Ct));
        // Any refused write counts (a FK violation, or an RLS/row-version miss); what matters is that the referenced row survives.
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        await using (var survivor = Db()) Assert.True(await survivor.TrainingTypes.AnyAsync(t => t.Id == type.Id, Ct));
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "MD-03")]
    public async Task Matrix_edit_from_a_client_that_sends_no_type_keeps_the_link_while_the_reference_is_still_its_code()
    {
        // QA MD-03 #5: an older cached client resends the row without trainingTypeId.
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, CrewPlanningAll); await Token(client);
        var type = await CreateTrainingType(client, "MD03-KEEP");
        var linked = TrainingRequirement("MD03-KEEP", type.Id);
        var saved = await Accepted(client, CrewBase + "/competence-matrix", linked);
        var kept = await Accepted(client, CrewBase + "/competence-matrix", linked with { TrainingTypeId = null, ExpectedVersion = saved.Version, Reference = "md03-keep", Mandatory = false });
        var row = (await client.GetFromJsonAsync<CrewCompetenceMatrix>($"/api/v1/{CrewBase}/competence-matrix", Ct))!.Items.Single(r => r.Id == linked.Id);
        Assert.Equal(("MD03-KEEP", type.Id, "Linked", false), (row.Reference, row.TrainingType!.Id, row.TrainingTypeState, row.Mandatory));
        // A different text is a deliberate change to free text: the link is dropped and the row needs review, nothing is guessed.
        await Accepted(client, CrewBase + "/competence-matrix", linked with { TrainingTypeId = null, ExpectedVersion = kept.Version, Reference = "MD03-FREE" });
        row = (await client.GetFromJsonAsync<CrewCompetenceMatrix>($"/api/v1/{CrewBase}/competence-matrix", Ct))!.Items.Single(r => r.Id == linked.Id);
        Assert.Equal(("MD03-FREE", null, "ReviewRequired"), (row.Reference, row.TrainingType?.Id, row.TrainingTypeState));
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "MD-03")]
    public async Task Training_plan_item_chooses_an_active_type_of_its_own_tenant_and_keeps_a_deactivated_one()
    {
        Guid active, inactive, foreign;
        await using (var db = Db())
        {
            (active, inactive) = (Guid.NewGuid(), Guid.NewGuid());
            db.TrainingTypes.Add(new TrainingType { TenantId = seed.Tenants[0].Id, Id = active, Code = "MD03-PLAN-A", Name = "FICTIONAL plan course", Category = "Company" });
            db.TrainingTypes.Add(new TrainingType { TenantId = seed.Tenants[0].Id, Id = inactive, Code = "MD03-PLAN-I", Name = "FICTIONAL retired course", Category = "Company",
                Status = "Inactive", StatusChangedAt = DateTimeOffset.UtcNow, StatusReason = "FICTIONAL retired" });
            await db.SaveChangesAsync(Ct);
        }
        await using (var other = Db(seed.Tenants[1].Id))
        {
            foreign = Guid.NewGuid();
            other.TrainingTypes.Add(new TrainingType { TenantId = seed.Tenants[1].Id, Id = foreign, Code = "MD03-PLAN-F", Name = "FICTIONAL other tenant course", Category = "Company" });
            await other.SaveChangesAsync(Ct);
        }
        await using var host = HrHost(extra: HrTalent); using var client = await HrTalentClient(host);
        var person = await HrJson(await HrSend(client, "hr/people", new { personType = "Shore", displayName = (string?)null, sourceKind = "UserDeclared", sourceRef = (string?)null }));
        var personId = person.GetProperty("id").GetGuid();
        object Create(Guid? type, string? code = null) => new { personId, vesselId = (Guid?)null, requirementId = (Guid?)null, requirementCode = code, title = "FICTIONAL course item",
            dueDate = (DateOnly?)null, plannedDate = (DateOnly?)null, provider = (string?)null, trainingTypeId = type };
        // Another tenant's type is unknown here (never "inactive", which would leak that it exists); a deactivated type is refused.
        Assert.Equal("validation_failed", await HrRefused(client, "training-plan", Create(foreign), HttpStatusCode.BadRequest));
        Assert.Equal("training_type_inactive", await HrRefused(client, "training-plan", Create(inactive), HttpStatusCode.Conflict));
        Assert.Equal("validation_failed", await HrRefused(client, "training-plan", Create(active, "MD03-OTHER"), HttpStatusCode.BadRequest));
        var item = await HrJson(await HrSend(client, "hr/training-plan", Create(active)));
        Assert.Equal(("MD03-PLAN-A", "Linked"), (item.GetProperty("requirementCode").GetString(), item.GetProperty("trainingTypeState").GetString()));
        Assert.Equal(active, item.GetProperty("trainingType").GetProperty("id").GetGuid());
        // A free-text code without a type is kept and shown as review required (nothing is invented).
        var free = await HrJson(await HrSend(client, "hr/training-plan", Create(null, "MD03-FREE")));
        Assert.Equal("ReviewRequired", free.GetProperty("trainingTypeState").GetString());

        // Once the linked type is deactivated, the item keeps it on edit; the database refuses deleting it.
        await using (var db = Db())
        {
            var type = await db.TrainingTypes.SingleAsync(t => t.Id == active, Ct);
            type.Status = "Inactive"; type.StatusChangedAt = DateTimeOffset.UtcNow; type.StatusReason = "FICTIONAL retired"; type.Revision++;
            await db.SaveChangesAsync(Ct);
        }
        var id = item.GetProperty("id").GetGuid();
        var edited = await HrJson(await HrSend(client, $"hr/training-plan/{id}", new { expectedVersion = HrVersion(item), requirementCode = (string?)null, title = "FICTIONAL course item (rev)",
            dueDate = (DateOnly?)null, plannedDate = (DateOnly?)null, provider = (string?)null, trainingTypeId = active }, put: true));
        Assert.Equal("Inactive", edited.GetProperty("trainingType").GetProperty("status").GetString());
        await using (var db = Db())
        {
            db.TrainingTypes.Remove(await db.TrainingTypes.SingleAsync(t => t.Id == active, Ct));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "MD-03")]
    public async Task Backfill_links_exact_codes_of_the_same_tenant_only_and_is_idempotent()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, CrewPlanningAll); await Token(client);
        // Free-text rows written as before the link: one exact code, one lower-case variant, one code only another tenant defines.
        var exact = TrainingRequirement("MD03-BF", null); var lower = TrainingRequirement("md03-bf2", null); var foreign = TrainingRequirement("MD03-BF-F", null);
        foreach (var command in new[] { exact, lower, foreign }) await Accepted(client, CrewBase + "/competence-matrix", command);
        var bf = await CreateTrainingType(client, "MD03-BF"); await CreateTrainingType(client, "MD03-BF2");
        await using (var other = Db(seed.Tenants[1].Id))
        {
            other.TrainingTypes.Add(new TrainingType { TenantId = seed.Tenants[1].Id, Id = Guid.NewGuid(), Code = "MD03-BF-F", Name = "FICTIONAL other tenant", Category = "Other" });
            await other.SaveChangesAsync(Ct);
        }
        async Task<TrainingTypeLinkBackfill.Result> Run()
        {
            await using var admin = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty,
                new("system:training-type-link-backfill", "System", "md03-backfill-" + Guid.NewGuid().ToString("N")), administrativeImport: true);
            await using var tx = await admin.Database.BeginTransactionAsync(Ct);
            var result = await TrainingTypeLinkBackfill.RunAsync(admin, Ct);
            await tx.CommitAsync(Ct);
            return result;
        }
        var first = await Run();
        Assert.True(first.RequirementsLinked >= 1);
        await using (var db = Db())
        {
            var rows = await db.CrewCompetenceRequirements.Where(r => r.Id == exact.Id || r.Id == lower.Id || r.Id == foreign.Id).ToDictionaryAsync(r => r.Id, Ct);
            Assert.Equal(bf.Id, rows[exact.Id].TrainingTypeId);
            Assert.Null(rows[lower.Id].TrainingTypeId);
            Assert.Null(rows[foreign.Id].TrainingTypeId);
            // Reference metadata only: the requirement revision is unchanged and the link is audited.
            Assert.Equal(1, rows[exact.Id].Revision);
            Assert.Contains(await db.AuditEvents.Where(a => a.ResourceId == exact.Id).Select(a => a.ChangeSummary ?? "").ToArrayAsync(Ct),
                a => a.Contains("TrainingTypeId", StringComparison.Ordinal));
            Assert.False(await db.TrainingTypes.AnyAsync(t => t.Code == "MD03-BF-F", Ct));
        }
        var second = await Run();
        Assert.Equal(0, second.RequirementsLinked);
    }
}
