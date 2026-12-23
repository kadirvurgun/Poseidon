using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT5 (B-02, T37, UAT-SEC-05): the central audit history now offers work permits, SIMOPS reviews, risk, MOC, work orders, tug
// readiness decisions, tenant definitions and HR rows, each behind the module's own read right; safety events, ideas and saved
// reports additionally follow the module's record scope. Synthetic audit rows are appended with SQL (the audit table is
// append-only, INSERT stays allowed); they carry no business text.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] AuditUat5Base = ["directory.read", "audit.read", "mode.tug", "mode.cross"];

    private async Task<Guid> AppendAuditRow(string type, Guid? vessel)
    {
        await using var db = Db();
        var id = Guid.NewGuid(); var resource = Guid.NewGuid(); var tenant = seed.Tenants[0].Id; var at = DateTimeOffset.UtcNow.AddMinutes(-5);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO audit."AuditEvents" ("Id","TenantId","ActorId","ActorType","Action","EntityType","EntityId","CorrelationId","OccurredAt","VesselId","ResourceId")
            VALUES ({id},{tenant},{Guid.NewGuid().ToString()},'User','Modified',{type},{resource.ToString()},{Guid.NewGuid().ToString("N")},{at},{vessel},{resource})
            """, Ct);
        return resource;
    }

    private static void AuditUat5Permissions(WebApplicationFactory<Program> host, params string[] extra)
    {
        var settings = host.Services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. AuditUat5Base, .. extra] };
    }

    public static TheoryData<string, bool, string[]> AuditUat5Modules => new()
    {
        { nameof(WorkPermit), true, ["hse.ptw.read"] },
        { nameof(WorkPermitGasReading), true, ["hse.ptw.read"] },
        { nameof(SimopsReview), true, ["hse.ptw.read"] },
        { nameof(RiskAssessment), true, ["hse.risk.read"] },
        { nameof(RiskPeriodicReview), true, ["hse.risk.read"] },
        { nameof(RiskTemplateRevision), false, ["hse.risk_template.read"] },
        { nameof(RiskMethod), false, ["hse.risk.read"] },
        { nameof(MocRecord), true, ["hse.moc.read"] },
        { nameof(MocDecision), true, ["hse.moc.read"] },
        { nameof(WorkOrder), true, ["workorder.read", "equipment.read", "maintenance.read"] },
        { nameof(TugReadinessDecision), true, ["tug.read"] },
        { nameof(TenantDefinition), false, ["config.read"] },
        { nameof(Employment), false, ["hr.employment.read"] },
        { nameof(HrLeaveRequest), false, ["hr.leave.read"] },
        { nameof(HrContract), false, ["hr.contract.read"] },
        { nameof(HrRuleSet), false, ["hr.rule.read"] },
    };

    [Theory]
    [MemberData(nameof(AuditUat5Modules))]
    public async Task Audit_new_module_rows_need_the_module_read_right(string type, bool onVessel, string[] right)
    {
        await using var host = Host(auditRead: true); using var client = Client(host);
        var resource = await AppendAuditRow(type, onVessel ? SeedVessel.Id : null);
        var query = $"/api/v1/audit?entityType={type}&resourceId={resource}";

        AuditUat5Permissions(host);
        var hidden = (await client.GetFromJsonAsync<AuditPageDto>(query, Ct))!;
        Assert.Equal(0, hidden.Total); Assert.Empty(hidden.Items);

        AuditUat5Permissions(host, right);
        var shown = (await client.GetFromJsonAsync<AuditPageDto>(query, Ct))!;
        var row = Assert.Single(shown.Items);
        Assert.Equal((type, resource), (row.EntityType, row.ResourceId));
        Assert.Equal(AuditHistoryEndpoints.EntityCodes[type], row.EntityCode);
        Assert.NotEqual("unknown", row.EntityCode);
    }

    [Theory]
    [InlineData(nameof(SafetyEvent), "hse.safety_event.read")]
    [InlineData(nameof(SafetyEventRevision), "hse.safety_event.read")]
    [InlineData(nameof(IdeaRecord), "improvement.idea.decide")]
    [InlineData(nameof(IdeaEvaluation), "improvement.idea.decide")]
    [InlineData(nameof(ReportDefinition), "unused")]
    public async Task Audit_rows_of_a_record_outside_the_module_scope_stay_hidden_even_with_the_read_right(string type, string right)
    {
        // The resource does not exist (or is a draft/another person's record for the module): the module would not show it,
        // so neither does the audit history.
        await using var host = Host(auditRead: true); using var client = Client(host);
        var resource = await AppendAuditRow(type, type.StartsWith("Safety", StringComparison.Ordinal) ? SeedVessel.Id : null);
        foreach (var permissions in new string[][] { [], [right] }) {
            AuditUat5Permissions(host, permissions);
            var page = (await client.GetFromJsonAsync<AuditPageDto>($"/api/v1/audit?entityType={type}&resourceId={resource}", Ct))!;
            Assert.Equal(0, page.Total); Assert.Empty(page.Items);
        }
    }

    [Fact]
    public async Task Audit_new_module_rows_keep_vessel_scope()
    {
        await using var host = Host(auditRead: true); using var client = Client(host);
        var otherTenant = seed.Vessels.First(x => x.TenantId != SeedVessel.TenantId);
        var resource = await AppendAuditRow(nameof(WorkPermit), otherTenant.Id);
        AuditUat5Permissions(host, "hse.ptw.read");
        var page = (await client.GetFromJsonAsync<AuditPageDto>($"/api/v1/audit?entityType={nameof(WorkPermit)}&resourceId={resource}", Ct))!;
        Assert.Equal(0, page.Total);
    }
}
