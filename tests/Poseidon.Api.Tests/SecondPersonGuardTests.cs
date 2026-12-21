using System.Text.RegularExpressions;
using Xunit;

namespace Poseidon.Api.Tests;

// Source guard, not a database test (NP-01/02 safety QA5, finding 1 and 2): every second-person step that feeds GO or RELEASE compares persons both ways
// through the one helper PersonAccounts.Distinct (or PersonAccounts.Resolved in a reader that counts such a step later). The decider and every earlier writer,
// declarer, executor or requester must be resolved to a person; otherwise the step is refused (person_link_required_to_decide / writer_person_link_required)
// or, in a reader, does not count. Every API file that compares accounts by person stands here: a new file, or a new comparison or helper call in a listed
// file, fails until it is listed with its decision.
[Trait("Requirement", "NP-01")]
[Trait("Requirement", "NP-02")]
public sealed class SecondPersonGuardTests
{
    private static readonly Regex Comparison = new(@"PersonAccounts\.(Same|Own|All|Canonical|Linked|Persons)\(", RegexOptions.CultureInvariant);
    private static readonly Regex Helper = new(@"PersonAccounts\.(Distinct|Resolved)\(|await Distinct\(", RegexOptions.CultureInvariant);
    private static readonly Regex Direct = new(@"HrPersonAccounts", RegexOptions.CultureInvariant);

    // File -> (comparisons, helper calls, direct link queries, the decision sites in the file).
    private static readonly Dictionary<string, (int Comparisons, int Helpers, int Direct, string Sites)> Sites = new(StringComparer.Ordinal)
    {
        ["ReadinessEasing.cs"] = (0, 1, 6, "the helper itself (PersonAccounts.Distinct/Resolved/Linked); readiness-change confirm and its Blocked flag (Involved)"),
        ["CertificateAssertions.cs"] = (0, 1, 0, "certificate Verified (VerifierRefusal): verifier against every writer of the certificate"),
        ["CrewComplianceEndpoints.cs"] = (1, 2, 2, "credential verification against every declarer (Declarer keeps unattributed revisions out); competence sign-off against every recorder; holder and subject checks query the links directly"),
        ["WorkOrderExecutionEndpoints.cs"] = (1, 1, 0, "work-order VERIFY against every executor, starter and submitter; Canonical feeds the policy comparison"),
        ["TugWeatherEndpoints.cs"] = (3, 3, 0, "weather VERIFY against every writer and withdrawal CONFIRM against the requester and every writer (local Distinct wrapper); Own feeds the policy, All marks own rows in the list"),
        ["TugWeatherReader.cs"] = (0, 1, 0, "tug GO against everyone who took adverse weather away (TookAdverseAway)"),
        ["TugReadinessEndpoints.cs"] = (0, 1, 0, "tow equipment verification against the item writer and every revision writer"),
        ["TugAssignmentEndpoints.cs"] = (0, 1, 0, "tug assignment acceptance by the Tug Master against the proposer"),
        ["TowageEndpoints.cs"] = (1, 1, 0, "towage plan APPROVE against every author and the submitter; Own feeds the policy"),
        ["MaintenancePostponementEndpoints.cs"] = (0, 1, 0, "postponement decision against the requester (same person refused for both outcomes, links needed to approve)"),
        ["RiskAssessmentEndpoints.cs"] = (1, 1, 0, "risk assessment approval against every author and the submitter; Own feeds the policy"),
        ["CompanyRuleEndpoints.cs"] = (1, 1, 0, "approval of a rule that GO or RELEASE reads (second person only) against every author; Own feeds the policy"),
        ["TenantDefinitionEndpoints.cs"] = (1, 1, 0, "publication of the severity policy against every author; Own feeds the policy"),
        ["CrewWorkRestEndpoints.cs"] = (1, 1, 0, "hours of rest VERIFY against every author; All marks the reader's own record"),
        ["SafetyRecordEndpoints.cs"] = (2, 1, 1, "muster list / drill APPROVE or ACCEPT against every author; Same at the acknowledgement of a Master decision (after RELEASE, feeds nothing) and Own for the policy; the leader check queries links directly"),
        ["SafetyInvestigationEndpoints.cs"] = (0, 1, 0, "closure without investigation: held for a second person unless closer and assessor are two resolved persons"),
        ["MaintenanceCurrentReader.cs"] = (1, 1, 0, "reader: verified work counts only when the verifier and every doer are resolved (Resolved) and differ (Canonical)"),
        ["DefectLifecycleEndpoints.cs"] = (1, 1, 0, "reader: an assessment settles a lowered criticality only when the assessor and every writer are resolved (Resolved) and differ (Canonical)"),
    };
    // Files that compare persons but feed neither GO nor RELEASE, or whose step is still open (reported, not hidden).
    private static readonly Dictionary<string, (int Comparisons, int Helpers, int Direct, string Why)> Outside = new(StringComparer.Ordinal)
    {
        ["QualifiedOwningDocumentReader.cs"] = (1, 0, 0, "OPEN after QA5: the human review of a tug capability document compares the reviewer with the writer by Same; the review step itself compares accounts (HumanReview module)"),
        ["AccountPersonLabels.cs"] = (0, 0, 1, "display names only"),
        ["CrewAppraisalEndpoints.cs"] = (0, 0, 6, "appraisals: no readiness input"),
        ["HrEndpoints.Movement.cs"] = (0, 0, 1, "HR: the links themselves"), ["HrEndpoints.ShiftCase.cs"] = (0, 0, 8, "HR: the links themselves"),
        ["RewardEndpoints.cs"] = (0, 0, 1, "rewards: no readiness input"), ["ShipRecordEndpoints.cs"] = (0, 0, 1, "ship records: own-person filter, no decision"),
        ["TugRecordEndpoints.cs"] = (0, 0, 1, "display names only"),
    };

    private static string ApiDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Poseidon.slnx"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("Poseidon.slnx"), "backend", "Poseidon.Api");
    }

    [Fact]
    public void Every_person_comparison_in_the_api_is_listed_and_every_readiness_site_uses_the_shared_helper()
    {
        var found = new Dictionary<string, (int, int, int)>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(ApiDirectory(), "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
        {
            var text = File.ReadAllText(path); var counts = (Comparison.Matches(text).Count, Helper.Matches(text).Count, Direct.Matches(text).Count);
            if (counts != (0, 0, 0)) found[Path.GetFileName(path)] = counts;
        }
        var listed = Sites.ToDictionary(s => s.Key, s => (s.Value.Comparisons, s.Value.Helpers, s.Value.Direct)).Concat(Outside.ToDictionary(s => s.Key, s => (s.Value.Comparisons, s.Value.Helpers, s.Value.Direct)));
        Assert.Equal(listed.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key} {x.Value}"), found.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key} {x.Value}"));
        Assert.All(Sites, s => Assert.True(s.Value.Helpers > 0, s.Key + " is a readiness decision site without PersonAccounts.Distinct/Resolved"));
    }

    [Fact]
    public void The_helper_refuses_an_unresolved_decider_or_writer_and_the_database_says_the_same()
    {
        var easing = File.ReadAllText(Path.Combine(ApiDirectory(), "ReadinessEasing.cs"));
        Assert.Contains("internal const string WriterLinkRequired = \"writer_person_link_required\";", easing);
        Assert.Contains("if (!await Linked(db, decider, ct)) return LinkRequired;", easing);
        Assert.Contains("return (await Resolved(db, ids, ct)).Count == ids.Length ? null : WriterLinkRequired;", easing);
        // The triggers of the weather record, the GO and the readiness confirmation compare with hr.distinct_persons; only RETURN (stricter) keeps hr.same_person.
        var migration = File.ReadAllText(Path.Combine(ApiDirectory(), "..", "Poseidon.Persistence", "Migrations", "20261216080330_TugWeather.cs"));
        Assert.Equal(5, Regex.Matches(migration, @"NOT hr\.distinct_persons\(").Count);
        Assert.Contains("IF NOT hr.known_person(NEW.\"TenantId\",NEW.\"ActorId\")", migration);
        Assert.Equal(4, Regex.Matches(migration, @"hr\.same_person\(").Count); // the function, its use in distinct_persons, the RETURN case and the drop
    }
}
