using System.Reflection;
using System.Text.RegularExpressions;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// S7 WP-A DEV-051 / T-S7-005 (18.01 Backlog row 52): protected crew fields never reach
// generic search, export or metric surfaces, and the new crew compliance contracts carry
// identifiers and codes only. Source/reflection guards (no database); the real-host
// regression with canary values is CrewComplianceTests (Integration, PG).
[Trait("Requirement", "DEV-051")]
public sealed class CrewPrivacyRegressionTests
{
    private static readonly Regex Protected = new(@"\b(Persons|CrewPersonalProfiles|CrewIdentityStorage|CrewProfileProtection|ProtectedFullName|ProtectedEmployeeNo|FullName|EmployeeNo|Nationality|CertificateNumber|CrewPersonalProfile)\b", RegexOptions.Compiled);

    private static string Source(string file)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Directory.Packages.props"))) root = root.Parent;
        Assert.NotNull(root);
        return File.ReadAllText(Path.Combine(root!.FullName, "backend", "Poseidon.Api", file));
    }

    [Theory]
    [InlineData("WorkspaceEndpoints.cs")]
    [InlineData("WorkspaceLensEndpoints.cs")]
    [InlineData("MetricEndpoints.cs")]
    [InlineData("AuditReadyEndpoints.cs")]
    [InlineData("AuditHistoryEndpoints.cs")]
    [InlineData("CrewEligibilityEvaluator.cs")]
    public void Generic_search_export_metric_and_eligibility_sources_never_touch_protected_crew_fields(string file)
    {
        var hits = Protected.Matches(Source(file)).Select(m => m.Value).Distinct().ToArray();
        Assert.True(hits.Length == 0, $"{file} references protected crew members: {string.Join(", ", hits)}");
    }

    private static readonly string[] Pii = ["FullName", "EmployeeNo", "Name", "Nationality", "CertificateNumber", "Issuer", "Email", "Phone",
        "ContactPhone", "DateOfBirth", "BirthDate", "Address", "Notes", "Limitations", "Rationale", "PersonId"];

    public static TheoryData<Type> Contracts() => new([typeof(CrewEligibilityResult), typeof(CrewEligibilityReason), typeof(CrewRequirementGap),
        typeof(SafeManningEvaluation), typeof(ManningRoleCoverage), typeof(SafeManningView), typeof(SafeManningDecisionDto), typeof(CrewCertificateRegisterRow),
        typeof(CrewCertificateRegister), typeof(CrewCredentialAssertionDto), typeof(CrewCredentialVerificationView), typeof(CrewCompetenceRecordDto),
        typeof(CrewCompetenceSignOffDto), typeof(CrewCompetenceView), typeof(CrewCompetenceMatrix), typeof(CrewCompetenceRequirementDto), typeof(CrewAuthorityDto),
        typeof(CrewCommandOutcome), typeof(SafeManningDecisionPage), typeof(ManningDispensation), typeof(ManningDispensationMember), typeof(ManningEvidenceOption)]);

    [Theory]
    [MemberData(nameof(Contracts))]
    public void Crew_compliance_contracts_carry_no_protected_personal_fields(Type type)
    {
        // Every nested record, array and nullable value is walked too: a field deep inside a view reaches the reader as well.
        var hits = new List<string>(); var seen = new HashSet<Type>();
        void Walk(Type t, string path)
        {
            t = Nullable.GetUnderlyingType(t) ?? t;
            if (t.IsArray) { Walk(t.GetElementType()!, path + "[]"); return; }
            if (t.IsGenericType && t.GetGenericArguments() is { Length: 1 } args && typeof(System.Collections.IEnumerable).IsAssignableFrom(t)) { Walk(args[0], path + "[]"); return; }
            if (t.IsPrimitive || t.IsEnum || t == typeof(string) || t.Namespace?.StartsWith("System", StringComparison.Ordinal) == true || !seen.Add(t)) return;
            foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance)) {
                // Notes of a matrix row describe the requirement. Notes of a competence record are read with the same right as the record itself (53.02 paragraph 160-190) and never reach an audit.
                var allowed = p.Name == "Notes" && (t == typeof(CrewCompetenceRequirementDto) || t == typeof(CrewCompetenceRecordDto))
                    // MD-03: the training type reference names a tenant catalog entry (e.g. "Basic safety"), never a person.
                    || p.Name == "Name" && t == typeof(TrainingTypeRefDto);
                if (!allowed && Pii.Contains(p.Name, StringComparer.OrdinalIgnoreCase)) hits.Add($"{path}.{p.Name}");
                Walk(p.PropertyType, $"{path}.{p.Name}");
            }
        }
        Walk(type, type.Name);
        Assert.Empty(hits);
    }

    [Fact]
    public void Every_audited_crew_compliance_code_is_registered()
    {
        foreach (var action in new[] { "CredentialRead", "CredentialVerificationRead", "CredentialVerificationCommand", "CrewCompetenceRead", "CrewCompetenceCommand", "SafeManningRead", "SafeManningCommand" })
            Assert.Contains(action, SecurityEventCodes.Actions);
        foreach (var result in new[] { "Attempted", "Success", "permission_denied", "resource_not_found", "invalid_query", "csrf_invalid", "invalid_idempotency_key",
                     "invalid_request", "validation_failed", "idempotency_key_reused", "version_conflict", "service_unavailable", "human_authority_required",
                     "separation_of_duties", "credential_document_required", "competence_requirement_unavailable", "evaluation_stale",
                     "evaluation_window_invalid", "linked_resource_unavailable", "manning_dispensation_required", "manning_dispensation_not_applicable", "manning_review_acknowledgement_required" })
            Assert.Contains(result, SecurityEventCodes.Results);
    }

    [Fact]
    public async Task Default_work_rest_source_is_unknown_so_no_evaluation_can_be_eligible()
    {
        var fact = await new UnavailableCrewWorkRestSource().ReadAsync(Guid.NewGuid(), Guid.NewGuid(), new(new(2026, 12, 1), new(2026, 12, 1)), TestContext.Current.CancellationToken);
        Assert.Equal(CrewWorkRestStates.Unknown, fact.State);
    }

    [Fact]
    public void Crew_compliance_sources_classify_serializable_failures_and_record_no_system_decision()
    {
        var endpoints = Source("CrewComplianceEndpoints.cs");
        Assert.Contains("PostgresFailure.", endpoints, StringComparison.Ordinal);
        // The decision row is written only from the authorized human command path.
        Assert.Single(Regex.Matches(endpoints, @"CrewSafeManningDecisions\.Add\("));
        Assert.DoesNotContain("CrewSafeManningDecisions.Add", Source("CrewEligibilityEvaluator.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("QualifiedEligible", Source("CrewEligibilityObservation.cs"), StringComparison.Ordinal);
    }
}
