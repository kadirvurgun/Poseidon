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
    private static readonly Regex Helper = new(@"PersonAccounts\.(Distinct|Resolved|Counted|Counter)\(|await Distinct\(", RegexOptions.CultureInvariant);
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
        ["SafetyInvestigationEndpoints.cs"] = (0, 2, 0, "closure without investigation: held for a second person unless closer and assessor are two resolved persons; QA6: investigation APPROVE, action VERIFY/EFFECTIVE and closure after an investigation (local Refusal wrapper)"),
        ["MaintenanceCurrentReader.cs"] = (1, 1, 0, "reader: verified work counts only when the verifier and every doer are resolved (Resolved) and differ (Canonical)"),
        ["DefectLifecycleEndpoints.cs"] = (1, 4, 0, "QA6: defect VERIFY/EFFECTIVE/CLOSE against every ACTION recorder (Distinct) and its Can flags; reader: a closure counts only with distinct resolved deciders (Counter); an assessment settles a lowered criticality only when resolved (Resolved) and different (Canonical)"),
        ["HumanReviewEndpoints.cs"] = (1, 1, 0, "QA6: evidence VERIFIED against the submitter and every evidence writer (Distinct); Same with the control author"),
        ["QualifiedOwningDocumentReader.cs"] = (0, 1, 0, "QA6 reader: MSMD, crew role and tow documents count only verified by a distinct resolved person (Counted)"),
        ["TugOwnedCapacity.cs"] = (0, 1, 0, "QA6 reader: the capability test and condition count for GO only verified by a distinct resolved person (Counted)"),
        ["RegulatoryQualificationEndpoints.cs"] = (0, 1, 0, "QA6: the IN_FORCE step against the draft author, the rule author and the previous step (Distinct)"),
        ["HrEndpoints.ShiftCase.cs"] = (3, 1, 8, "QA6: link approval (ApprovalRefusal): active link of the approver, proposers distinct (Distinct), never the person being linked or a person of the linked account (Persons, Same); Linked for the code; the rest queries the links themselves"),
    };
    // Files that compare persons but feed neither GO nor RELEASE, or whose step is still open (reported, not hidden).
    private static readonly Dictionary<string, (int Comparisons, int Helpers, int Direct, string Why)> Outside = new(StringComparer.Ordinal)
    {
        ["AccountPersonLabels.cs"] = (0, 0, 1, "display names only"),
        ["CrewAppraisalEndpoints.cs"] = (0, 0, 6, "appraisals: no readiness input"),
        ["HrEndpoints.Movement.cs"] = (0, 0, 1, "HR: the links themselves"),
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
    // NP-01/02 safety QA6, finding 6: counting PersonAccounts text alone let raw account comparisons through. Every decision or reader member that feeds RELEASE or GO
    // is named here and must reach the shared helper (or the named local wrapper of it); the readers of GO and RELEASE must call these members.
    private static readonly (string File, string Member, string Reaches, string Why)[] Feeds =
    [
        ("DefectLifecycleEndpoints.cs", "Task<TechnicalOutcome> Apply(", "PersonAccounts.Distinct(", "defect VERIFY / EFFECTIVENESS / CLOSE"),
        ("DefectLifecycleEndpoints.cs", "Task<Dictionary<Guid, long>> ClosedRevisions(", "PersonAccounts.Counter(", "reader of closed defects"),
        ("TugReadinessAssessor.cs", "Task<TugReadinessCheck[]> Defects(", "DefectLifecycleReader.ClosedRevisions(", "GO reads closed defects only through that reader"),
        ("HumanReviewEndpoints.cs", "Task<IResult> Save(", "PersonAccounts.Distinct(", "evidence VERIFIED"),
        ("QualifiedOwningDocumentReader.cs", "Read(", "PersonAccounts.Counted(", "MSMD, crew role and tow documents"),
        ("TugOwnedCapacity.cs", "Task<TugOwnedCapacity> Read(", "PersonAccounts.Counted(", "capability test and condition"),
        ("SafetyInvestigationEndpoints.cs", "Task<SafetyOutcome> Review(", "await Refusal(", "investigation APPROVE"),
        ("SafetyInvestigationEndpoints.cs", "Task<SafetyOutcome> ApplyStep(", "await Refusal(", "action VERIFY / EFFECTIVENESS"),
        ("SafetyInvestigationEndpoints.cs", "Task<SafetyOutcome> Close(", "await Refusal(", "closure after an investigation"),
        ("SafetyInvestigationEndpoints.cs", "Task<SafetyOutcome?> Refusal(", "PersonAccounts.Distinct(", "the local wrapper"),
        ("HrEndpoints.ShiftCase.cs", "Task<Outcome> DecideAccountLink(", "await ApprovalRefusal(", "link approval"),
        ("HrEndpoints.ShiftCase.cs", "Task<string?> ApprovalRefusal(", "PersonAccounts.Distinct(", "the link approval rule"),
        ("RegulatoryQualificationEndpoints.cs", "Task<IResult> Save(", "PersonAccounts.Distinct(", "IN_FORCE qualification"),
    ];
    // Account-only separation helpers in the API: each stays only as a first check before the person comparison, or outside RELEASE and GO, with its reason.
    private static readonly Dictionary<string, (int Count, string Why)> AccountOnly = new(StringComparer.Ordinal)
    {
        ["HumanReviewEndpoints.cs"] = (1, "kept as the first check (unknown fails closed); PersonAccounts.Distinct follows for every VERIFIED verification"),
        ["ControlEvidenceEndpoints.cs"] = (1, "control publication review: describes what evidence must show and verifies nothing; outside RELEASE and GO, which count only evidence verified by a distinct person"),
    };

    private static string Member(string text, string signature, string file)
    {
        var start = text.IndexOf(signature, StringComparison.Ordinal); Assert.True(start >= 0, file + ": " + signature + " not found");
        var next = Regex.Match(text[(start + signature.Length)..], @"\n    (private|internal|public) static ", RegexOptions.CultureInvariant);
        return next.Success ? text.Substring(start, signature.Length + next.Index) : text[start..];
    }

    [Fact]
    public void Every_member_that_feeds_release_or_go_reaches_the_shared_helper()
    {
        foreach (var (file, member, reaches, why) in Feeds)
            Assert.True(Member(File.ReadAllText(Path.Combine(ApiDirectory(), file)), member, file).Contains(reaches, StringComparison.Ordinal), $"{file} {member} ({why}) does not reach {reaches}");
    }

    [Fact]
    public void Every_account_only_separation_check_in_the_api_is_listed_with_its_reason()
    {
        var found = Directory.EnumerateFiles(ApiDirectory(), "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Select(p => (Name: Path.GetFileName(p), Count: Regex.Matches(File.ReadAllText(p), @"SeparationOfDuties\.Independent\(").Count)).Where(x => x.Count > 0)
            .OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => $"{x.Name} {x.Count}");
        Assert.Equal(AccountOnly.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key} {x.Value.Count}"), found);
    }
}
