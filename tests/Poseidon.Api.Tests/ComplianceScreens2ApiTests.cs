using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-COMPLIANCE-2 (13.05 screens 2, 3, 32-34, 48, 49, 70, 71, 73, 75, 97, 98, 116, 119, 124). Real host and owned
// PostgreSQL; FICTIONAL records only, no legal text and no human sign-off. AUTHORED; execution DEFERRED (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] CertificateScreens = ["statutory-readiness", "cert-document-register", "ism-certification", "mlc-certification", "isps-security", "bwm-compliance", "loadline-control", "environmental-records"];
    private static CommandSectionDto ComplianceSection(CommandDashboardDto dto, string key) => dto.Sections.Single(s => s.Key == key);

    [Fact]
    [Trait("Requirement", "SCREENS-COMPLIANCE-2")]
    public async Task Certificate_screens_need_the_certificate_permission_and_an_empty_source_is_not_zero()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        foreach (var screen in CertificateScreens)
            await AssertCode(await client.GetAsync($"{CommandPath}{screen}?vesselId={SeedVessel.Id}", Ct), HttpStatusCode.Forbidden, "permission_denied");
        ReportingActor(host.Services, "certificate.read");
        var menu = (await client.GetFromJsonAsync<WorkspaceDto>("/api/v1/workspace", Ct))!.Destinations.Select(d => d.Key).ToArray();
        Assert.All(CertificateScreens, screen => Assert.Contains(screen, menu)); Assert.DoesNotContain("auditor-mode", menu);

        var register = await Command(client, "cert-document-register", SeedVessel.Id);
        Assert.Equal((CommandDashboards.NotCollected, (int?)null), (ComplianceSection(register, "certificate_register").State, ComplianceSection(register, "certificate_register").Total));
        // The product has no list of required certificates, so nothing can say that the register is complete.
        Assert.Equal((CommandDashboards.NotConfigured, (int?)null), (ComplianceSection(register, "required_certificates").State, ComplianceSection(register, "required_certificates").Total));
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId);
        await AssertCode(await client.GetAsync($"{CommandPath}cert-document-register?vesselId={foreign.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMPLIANCE-2")]
    public async Task Code_screens_place_a_certificate_only_by_its_declared_words_and_state_no_validity()
    {
        await using var host = Host(); using var client = Client(host); ReportingActor(host.Services, "certificate.read", "certificate.write"); await Token(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var security = await DatedCertificate(client, "FICTIONAL Ship Security certificate", today.AddYears(-1), today.AddYears(1));
        var undated = await DatedCertificate(client, "FICTIONAL Load Line certificate", null, null);
        var other = await DatedCertificate(client, "FICTIONAL Document of Compliance", today.AddYears(-1), today.AddYears(1));

        var register = ComplianceSection(await Command(client, "cert-document-register", SeedVessel.Id), "certificate_register");
        Assert.Equal(new[] { security.Id, undated.Id, other.Id }.Order(), register.Rows.Select(r => r.SourceId).Order());
        var row = Assert.Single(ComplianceSection(await Command(client, "isps-security", SeedVessel.Id), "security_certificates").Rows);
        Assert.Equal((security.Id, "Certificate", (DateOnly?)today.AddYears(1)), (row.SourceId, row.Kind, row.DueDate));
        Assert.Contains(CommandDashboards.CertificateFileNotLinked, row.Reasons);
        Assert.Contains(row.Facts, f => f.Key == "issuer" && f.Value == "FICTIONAL issuer");
        // Nobody recorded an assertion: the fact says so instead of being left out.
        Assert.Contains(row.Facts, f => f.Key == "verification" && f.Value != "VERIFIED");

        var line = Assert.Single(ComplianceSection(await Command(client, "loadline-control", SeedVessel.Id), "loadline_certificates").Rows);
        Assert.Equal((undated.Id, (DateOnly?)null), (line.SourceId, line.DueDate)); Assert.Contains(CommandDashboards.DateNotRecorded, line.Reasons);
        // A name that several instruments use names no code, and a readable register without a match is an honest zero.
        foreach (var (screen, section) in new[] { ("ism-certification", "ism_certificates"), ("mlc-certification", "mlc_certificates") })
            Assert.Equal((CommandDashboards.Available, (int?)0), (ComplianceSection(await Command(client, screen, SeedVessel.Id), section).State, ComplianceSection(await Command(client, screen, SeedVessel.Id), section).Total));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMPLIANCE-2")]
    public async Task Inspection_history_lists_only_audit_findings_and_names_its_missing_sources()
    {
        await using var host = Host(); using var client = Client(host);
        ReportingActor(host.Services, SafetyEventPolicy.ReadPermission, SafetyEventPolicy.ReportPermission); await Token(client);
        // The anchor is the inspection list: reading safety events alone opens the finding review, not the inspection history.
        await AssertCode(await client.GetAsync($"{CommandPath}inspection-memory?vesselId={SeedVessel.Id}", Ct), HttpStatusCode.Forbidden, "permission_denied");
        async Task<SafetyEventDto> Submitted(SafetyEventDraftFields content)
        {
            var draft = await RiskOk<SafetyEventDto>(await Send(client, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, content)));
            return await RiskOk<SafetyEventDto>(await Send(client, SafetyPath($"/{draft.Id}/submit"), new SafetyEventSubmitCommand(draft.Version, draft.Hash)));
        }
        await Submitted(NearMiss(DateTimeOffset.UtcNow.AddHours(-3)));
        var finding = await Submitted(NearMiss(DateTimeOffset.UtcNow.AddHours(-2)) with { Category = "AUDIT_FINDING" });
        var review = await Command(client, "assurance-review", SeedVessel.Id);
        Assert.Equal(finding.Id, Assert.Single(ComplianceSection(review, "audit_findings_open").Rows).SourceId);
        Assert.Equal((CommandDashboards.NotConfigured, (int?)null), (ComplianceSection(review, "audit_programme").State, ComplianceSection(review, "audit_programme").Total));
        Assert.DoesNotContain("assurance_imports_pending", review.Sections.Select(s => s.Key));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMPLIANCE-2")]
    public async Task Auditor_view_withholds_packs_without_a_current_vessel_appointment()
    {
        await using var host = Host(); using var client = Client(host); GraphPermissionsForTest(host.Services);
        var settings = host.Services.GetRequiredService<FederationSettings>(); var now = DateTimeOffset.UtcNow;
        var pack = new AuditPackManifest { TenantId = SeedVessel.TenantId, VesselId = SeedVessel.Id, Id = Guid.NewGuid(), AsOf = now.AddHours(-1), ManifestHash = new('A', 64), ItemCount = 2, UnavailableChains = 1,
            CreatedBy = actorId, CreatedAt = now.AddHours(-1) };
        await using (var db = Db()) { db.AuditPackManifests.Add(pack); await db.SaveChangesAsync(Ct); }
        void Appoint(DateTimeOffset until) => settings.Memberships[0] = settings.Memberships[0] with { ActorKind = "Human", RoleReferences = [ReviewRole.ToString("D")], Permissions = [.. GraphPermissions, "audit.read", "human.trace.read"],
            HumanTraceReaders = [new(Guid.NewGuid(), SeedVessel.Id, Guid.NewGuid(), Guid.NewGuid(), ReviewRole, ["Verification", "Decision"], [], now.AddHours(-2), until)] };

        Appoint(now.AddHours(-1));
        var withheld = ComplianceSection(await Command(client, "auditor-mode", SeedVessel.Id), "audit_packs");
        Assert.Equal((CommandDashboards.Unavailable, "SOURCE_WITHHELD", (int?)null), (withheld.State, withheld.Reason, withheld.Total)); Assert.Empty(withheld.Rows);
        Appoint(now.AddHours(1));
        var row = Assert.Single(ComplianceSection(await Command(client, "auditor-mode", SeedVessel.Id), "audit_packs").Rows);
        Assert.Equal((pack.Id, CommandDashboards.Compiled, $"/app/audit-ready/{SeedVessel.Id}"), (row.SourceId, row.State, row.Href));
        Assert.Contains(CommandDashboards.PackIncomplete, row.Reasons);
        Assert.Contains(row.Facts, f => f.Key == "item_count" && f.Value == "2");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMPLIANCE-2")]
    public async Task Reason_control_and_step_screens_are_withheld_without_control_access()
    {
        await using var host = Host(regulatoryRead: true); using var client = Client(host);
        foreach (var screen in new[] { "why-engine", "operational-control-library", "verification-gates" })
        {
            var none = await Regulatory(client, screen); Assert.Equal("VESSEL_NOT_SELECTED", none.Assessment.State);
            var withheld = await Regulatory(client, $"{screen}?vesselId={SeedVessel.Id}"); Assert.Equal("WITHHELD", withheld.Assessment.State);
            Assert.All(new[] { none, withheld }, x => { Assert.Null(x.Reasons); Assert.Null(x.Controls); Assert.Null(x.Gates); });
        }
        // The rule body keeps its own permission: the register permission alone returns no criteria and no empty list.
        Assert.Null((await Regulatory(client, "applicability-rule-builder")).Rules);
        await AssertCode(await client.GetAsync(RegulatoryPath + "verification-gates?q=x", Ct), HttpStatusCode.BadRequest, "invalid_query");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMPLIANCE-2")]
    public async Task Recorded_reasons_open_steps_and_rule_criteria_come_from_the_owning_records()
    {
        await using var host = Host(); using var client = Client(host);
        GraphPermissionsForTest(host.Services); await Token(client);
        var (rule, _, _) = await AdmittedByCommands(client, host.Services);
        var reasons = await Regulatory(client, "why-engine?vesselId=" + SeedVessel.Id);
        var reason = Assert.Single(reasons.Reasons!.Items, r => r.RuleId == rule.Current.Id);
        Assert.Equal("APPLICABLE", reason.Result); Assert.NotEmpty(reason.Factors); Assert.All(reason.Factors, f => Assert.Equal("TRUE", f.Truth));

        async Task<RegulatoryGateDto> Gate() => (await Regulatory(client, "verification-gates?vesselId=" + SeedVessel.Id)).Gates!.Items.Single(g => g.RequirementId == rule.Current.RequirementId);
        Assert.Equal(["CONTROL_NOT_LINKED"], (await Gate()).OpenSteps);
        // The synthetic draft control of the vessel has no requirement link; the library lists it, the step page does not.
        var seeded = ControlEvidenceFixtures.Id(SeedVessel.Id, "Control");
        Assert.Equal([seeded], (await Regulatory(client, "operational-control-library?vesselId=" + SeedVessel.Id)).Controls!.Items.Select(x => x.Id));
        var passport = (await client.GetFromJsonAsync<CompliancePassportDto>(CompliancePath("passport"), Ct))!;
        using (var created = await Send(client, $"vessels/{SeedVessel.Id}/compliance-control-plan/candidates",
            new ControlCandidateCommand(passport.Applicability.EvaluationId!.Value, passport.Applicability.InputHash!, passport.Applicability.RuleSetHash!)))
            Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        // A draft control closes only the link step.
        var gate = await Gate();
        Assert.Equal(["CONTROL_NOT_PUBLISHED", "EVIDENCE_NOT_LINKED", "VERIFICATION_NOT_RECORDED"], gate.OpenSteps);
        Assert.Equal(gate.Control!.Id, Assert.Single((await Regulatory(client, "operational-control-library?vesselId=" + SeedVessel.Id)).Controls!.Items, x => x.Id != seeded).Id);

        var saved = (await Regulatory(client, "applicability-rule-builder")).Rules!.Items.Single(r => r.Id == rule.Current.Id);
        Assert.Equal(("READABLE", "IN_FORCE", "APPLICABLE"), (saved.State, saved.Qualification, saved.Result)); Assert.Contains(saved.Criteria, c => c.Field == "context.mode" && c.Operator == "EXISTS");

        // Rule revisions and qualification events need the read permission of the rule endpoints; the register permission alone shows neither.
        string[] ruleKinds = ["RULE_REVISION", "QUALIFICATION"];
        var changes = await Regulatory(client, "regulatory-change-register");
        Assert.False(changes.RuleRowsWithheld); Assert.Contains(changes.Changes!.Items, x => x.Kind == "RULE_REVISION" && x.Id == rule.Current.Id);
        await using (var registerHost = Host(regulatoryRead: true))
        {
            using var register = Client(registerHost);
            var limited = await Regulatory(register, "regulatory-change-register");
            Assert.True(limited.RuleRowsWithheld); Assert.NotEmpty(limited.Changes!.Items); Assert.DoesNotContain(limited.Changes.Items, x => ruleKinds.Contains(x.Kind));
            Assert.True((await Regulatory(register, "regulatory-impact")).RuleRowsWithheld);
            Assert.DoesNotContain((await Regulatory(register, "regulatory-change-radar")).Radar!.Items, x => x.Kind == "PENDING_QUALIFICATION");
        }

        // A changed profile makes the evaluation stale: no old result is repeated and the applicability step opens again.
        var profile = await Profile(client); await SaveProfile(client, profile, profile.Content with { Flag = new("Unknown") });
        Assert.All((await Regulatory(client, "why-engine?vesselId=" + SeedVessel.Id)).Reasons!.Items, r => Assert.Equal("REVIEW_REQUIRED", r.Result));
        Assert.Contains("APPLICABILITY_NOT_DECIDED", (await Gate()).OpenSteps);
    }
}
