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
    private static readonly Regex Comparison = new(@"PersonAccounts\.(Same|Own|All|Matcher|PersonsOf|Linked|Persons)\(", RegexOptions.CultureInvariant);
    private static readonly Regex Helper = new(@"PersonAccounts\.(Distinct|Resolved|Counted|Counter)\(|await Distinct\(", RegexOptions.CultureInvariant);
    private static readonly Regex Direct = new(@"HrPersonAccounts", RegexOptions.CultureInvariant);

    // File -> (comparisons, helper calls, direct link queries, the decision sites in the file).
    private static readonly Dictionary<string, (int Comparisons, int Helpers, int Direct, string Sites)> Sites = new(StringComparer.Ordinal)
    {
        ["ReadinessEasing.cs"] = (0, 1, 6, "the helper itself (PersonAccounts.Distinct/Resolved/Linked); readiness-change confirm and its Blocked flag (Involved)"),
        ["CertificateAssertions.cs"] = (0, 2, 0, "certificate Verified (VerifierRefusal): verifier against every writer of the certificate; QA8 reader: a recorded Verified is current only with distinct resolved persons (Decorate -> Counter)"),
        ["CrewEligibilityEvaluator.cs"] = (1, 1, 0, "QA8 reader: competence sign-offs count only when assessor and recorders are distinct resolved persons (Counter); PersonsOf keeps out the crew member's own person"),
        ["PersonCredentialFacts.cs"] = (1, 1, 0, "QA8 reader of person documents (UAT 23.12): a Verified document counts only when verifier and declarers are distinct resolved persons (Counter), the verifier is not the holder (PersonsOf) and the recorded CredentialVerification appointment still holds; every person document reader uses it"),
        ["EmergencyReadinessReader.cs"] = (0, 1, 0, "QA8 reader: approved muster lists and reviewed drills count only with an approver or reviewer distinct from every author by person (Decided -> Counter)"),
        ["CrewComplianceEndpoints.cs"] = (1, 2, 2, "credential verification against every declarer (Declarer keeps unattributed revisions out); competence sign-off against every recorder; holder and subject checks query the links directly"),
        ["WorkOrderExecutionEndpoints.cs"] = (1, 1, 0, "work-order VERIFY against every executor, starter and submitter; Matcher feeds the policy comparison"),
        ["TugWeatherEndpoints.cs"] = (3, 3, 0, "weather VERIFY against every writer and withdrawal CONFIRM against the requester and every writer (local Distinct wrapper); Own feeds the policy, All marks own rows in the list"),
        ["TugWeatherReader.cs"] = (0, 1, 0, "tug GO against everyone who took adverse weather away (TookAdverseAway)"),
        ["TugReadinessEndpoints.cs"] = (1, 1, 0, "tow equipment verification against the item writer and every revision writer; SEC-HARDENING 25.12.2026: Same refuses a GO by the proposer of the assignment (person)"),
        ["TugAssignmentEndpoints.cs"] = (0, 1, 0, "tug assignment acceptance by the Tug Master against the proposer"),
        ["TowageEndpoints.cs"] = (3, 1, 0, "towage plan APPROVE against every author and the submitter; Own feeds the policy; SEC-HARDENING 25.12.2026: Same refuses a briefing issue by any author of the briefing (person) and clears its Can flag"),
        ["MaintenancePostponementEndpoints.cs"] = (0, 1, 0, "postponement decision against the requester (same person refused for both outcomes, links needed to approve)"),
        ["RiskAssessmentEndpoints.cs"] = (1, 1, 0, "risk assessment approval against every author and the submitter; Own feeds the policy"),
        ["CompanyRuleEndpoints.cs"] = (1, 1, 0, "approval of a rule that GO or RELEASE reads (second person only) against every author; Own feeds the policy"),
        ["TenantDefinitionEndpoints.cs"] = (1, 1, 0, "publication of the severity policy against every author; Own feeds the policy"),
        ["CrewRestRecordEndpoints.cs"] = (0, 1, 1, "NP-04: an A2.3.14 exception is decided by a person distinct from the requester (Distinct) and never by the seafarer; the signer's and decider's own persons are read from the links directly (OwnPersons)"),
        ["CrewWorkRestEndpoints.cs"] = (1, 1, 1, "hours of rest VERIFY against every author; All marks the reader's own record; SEC-HARDENING 25.12.2026: the seafarer's own hours are read from the links directly (OwnHours)"),
        ["SafetyRecordEndpoints.cs"] = (2, 1, 1, "muster list / drill APPROVE or ACCEPT against every author; Same at the acknowledgement of a Master decision (after RELEASE, feeds nothing) and Own for the policy; the leader check queries links directly"),
        ["SafetyInvestigationEndpoints.cs"] = (1, 2, 0, "closure without investigation: held for a second person unless closer, assessor, reporters and investigation uploaders are distinct resolved persons; QA6: investigation APPROVE, action VERIFY/EFFECTIVE and closure after an investigation (local Refusal wrapper); QA7: Same refuses a closer who is the reporter or an uploader by person"),
        ["MaintenanceCurrentReader.cs"] = (1, 1, 0, "reader: verified work counts only when the verifier and every doer are resolved (Resolved) and share no person (Matcher, QA7 person sets)"),
        ["DefectLifecycleEndpoints.cs"] = (1, 4, 0, "QA6: defect VERIFY/EFFECTIVE/CLOSE against every ACTION recorder (Distinct) and its Can flags; reader: a closure counts only with distinct resolved deciders (Counter); an assessment settles a lowered criticality only when resolved (Resolved) and sharing no person with a writer (Matcher, QA7 person sets)"),
        ["HumanReviewEndpoints.cs"] = (0, 1, 0, "QA6: evidence VERIFIED against the submitter and every evidence writer (Distinct); QA7: the control authors are in the same Distinct list (VerificationInvolved), also for the readers"),
        ["QualifiedOwningDocumentReader.cs"] = (0, 1, 0, "QA6 reader: MSMD, crew role and tow documents count only verified by a distinct resolved person (Counted)"),
        ["TugReadinessAssessor.cs"] = (0, 1, 0, "QA7 reader: a tow equipment verification counts for GO only when verifier and every item writer are distinct resolved persons (Counter)"),
        ["TugOwnedCapacity.cs"] = (0, 1, 0, "QA6 reader: the capability test and condition count for GO only verified by a distinct resolved person (Counted)"),
        ["RegulatoryQualificationEndpoints.cs"] = (0, 1, 0, "QA6: the IN_FORCE step against the draft author, the rule author and the previous step (Distinct)"),
        ["HrEndpoints.ShiftCase.cs"] = (3, 1, 8, "QA6: link approval (ApprovalRefusal): active link of the approver, proposers distinct (Distinct), never the person being linked or a person of the linked account (Persons, Same); Linked for the code; the rest queries the links themselves"),
    };
    // Files that compare persons but feed neither GO nor RELEASE, or whose step is still open (reported, not hidden).
    private static readonly Dictionary<string, (int Comparisons, int Helpers, int Direct, string Why)> Outside = new(StringComparer.Ordinal)
    {
        ["AccountPersonLabels.cs"] = (0, 0, 1, "display names only"),
        ["CrewSelfServiceEndpoints.cs"] = (0, 0, 1, "NP-06 self-service: the own person of the reader and its person-checked review; a verified draft becomes a credential verification that RELEASE reads only through CrewEligibilityEvaluator (Counter)"),
        ["EmissionEndpoints.cs"] = (0, 0, 1, "NP-05 emissions: own symmetric person check (EmissionSecondPerson); no readiness input"),
        ["FinanceEndpoints.cs"] = (0, 0, 1, "NP-13 finance: own symmetric person check (FinanceSecondPerson); no readiness input"),
        ["PurchaseRequisitionEndpoints.cs"] = (1, 0, 0, "SEC-HARDENING 25.12.2026: an approver sharing a person with an author counts as an author (Same); no readiness input"),
        ["PayrollEndpoints.cs"] = (0, 0, 1, "NP-14 payroll: the seafarer's own person and the finance symmetric person check (Finance.SecondPerson); no readiness input"),
        ["CrewAppraisalEndpoints.cs"] = (0, 0, 6, "appraisals: no readiness input"),
        ["CrewPlanningEndpoints.cs"] = (1, 0, 1, "SEC-HARDENING 25.12.2026: rotation plan review by another person: never a person linked to the planned seafarer (links directly) or sharing a person with a preparer (Same); no readiness input"),
        ["HrEndpoints.Movement.cs"] = (0, 0, 1, "HR: the links themselves"),
        ["MembershipAdministrationEndpoints.cs"] = (0, 0, 1, "QA-062 user search by person name: active links of the tenant members only, display and search; no readiness input"),
        ["HrEndpoints.Talent.cs"] = (1, 0, 0, "SEC-HARDENING 25.12.2026: a competence or training record is not signed off by a person who shares a person with its recorder (Same); RELEASE reads competence only through CrewEligibilityEvaluator (Counter)"),
        ["HrEndpoints.PersonCredential.cs"] = (1, 0, 0, "SEC-HARDENING 25.12.2026: a person document verifier shares no person with a declarer (Same); RELEASE reads the verification only through PersonCredentialFacts (Counter)"),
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
        // NP-01/02 safety QA7.
        ("HumanReviewEndpoints.cs", "Task<IResult> Save(", "VerificationInvolved(", "evidence VERIFIED compares the control authors too (finding 5)"),
        ("QualifiedOwningDocumentReader.cs", "Read(", "HumanReviewEndpoints.VerificationInvolved(", "reader: the same involved list as the step (finding 5)"),
        ("TugOwnedCapacity.cs", "Task<TugOwnedCapacity> Read(", "HumanReviewEndpoints.VerificationInvolved(", "reader: the same involved list as the step (finding 5)"),
        ("ReadinessEasing.cs", "Task<HashSet<Guid>> ClosedEvents(", "SafetyEvents(db, vessel, ct)", "a closure waiting for a second person is no closure (finding 1)"),
        ("EmergencyReadinessReader.cs", "Task<DepartureCheck[]> Read(", "ReadinessEasing.ClosedEvents(", "drill findings close only through counted closures (finding 1)"),
        ("SafetyRecordEndpoints.cs", "Task<SafetyScenarioDto[]> Scenarios(", "ReadinessEasing.ClosedEvents(", "scenario line: the same (finding 1)"),
        ("SafetyEventReader.cs", "public async Task<SafetyEventBlockerSnapshot> ForVessel(", "SafetyEventPolicy.WaitingReasons(", "a waiting closure stays a readiness item (finding 1)"),
        ("PmsCommandCenterEndpoints.cs", "Plans)> Compose(", "DefectLifecycleReader.ClosedRevisions(", "departure technical input counts closures as GO does (finding 2)"),
        ("TugReadinessAssessor.cs", "Task<TowEquipmentAssessment> Equipment(", "PersonAccounts.Counter(", "tow equipment verification reader (finding 2)"),
        ("SafetyInvestigationEndpoints.cs", "Task<SafetyOutcome> Close(", "await Judged(", "closure compares reporters and investigation uploaders (finding 4)"),
        ("SafetyInvestigationEndpoints.cs", "Task<SafetyOutcome> Review(", "await Judged(", "investigation APPROVE compares reporters and uploaders (finding 4)"),
        // NP-01/02 safety QA8, finding 1: the readers of certificate verifications, crew credential verifications / competence sign-offs and approved muster lists.
        ("CertificateAssertions.cs", "Task<CertificateDto[]> Decorate(", "PersonAccounts.Counter(", "certificate Verified counts for RELEASE only with distinct resolved persons"),
        ("DepartureReadinessEndpoints.cs", "Task<DepartureCheck[]> Statutory(", "CertificateAssertions.Decorate(", "departure reads certificate verifications only through Decorate"),
        ("CrewEligibilityEvaluator.cs", "Task<CrewEligibilityResult> CoreAsync(", "PersonAccounts.Counter(", "credential verification and competence sign-off reader"),
        ("EmergencyReadinessReader.cs", "Task<DepartureCheck[]> Read(", "await Decided(", "approved muster lists and reviewed drills"),
        ("EmergencyReadinessReader.cs", "Task<HashSet<Guid>> Decided(", "PersonAccounts.Counter(", "the muster list / drill decision reader"),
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

    // NP-01/02 safety QA7, finding 6: a raw account comparison (== / != / .Contains on an actor, account, recorder, submitter, verifier, reporter, uploader or
    // author id) in a file that feeds RELEASE or GO fails here until it is listed with its reason. Person comparisons go through PersonAccounts.
    private static readonly Regex RawAccount = new(@"(?<![\w.])(?:" + IdPattern + @"\s*(?:==|!=)\s*" + Other + @"|" + Other + @"\s*(?:==|!=)\s*" + IdPattern + @"|\.Contains\(\s*" + IdPattern + @"\s*\))", RegexOptions.CultureInvariant);
    private const string IdPattern = @"[\w.!?]*(?:ActorId|AccountId|RecordedBy|RequestedBy|ProposedBy|SubmitterId|SubmittedBy|VerifiedBy|CompletedBy|ClosedBy|ReportedBy|AuthorId|EffectivenessBy|UploadedBy|ReporterId|Actor\.Id|\bactor)(?![\w.])";
    private const string Other = @"(?!null\b|Guid\.Empty\b)[\w.!?]+";
    private const string Receipt = "idempotency receipts and settings memberships are looked up by the exact account";
    private static readonly Dictionary<string, (int Count, string Why)> RawAccountAllowed = new(StringComparer.Ordinal)
    {
        ["ReadinessEasing.cs"] = (4, "the person-link queries of PersonAccounts themselves (All, Linked, Persons)"),
        ["CertificateAssertions.cs"] = (3, Receipt + "; the verifier is then compared by person (VerifierRefusal -> Distinct)"),
        ["CrewComplianceEndpoints.cs"] = (3, Receipt + "; a 'mine' display flag; the link query of the holder check"),
        ["WorkOrderExecutionEndpoints.cs"] = (4, Receipt + "; PreparedBy (RELEASE of the work order, a first check; VERIFY compares persons through Distinct); display flags"),
        ["TugAssignmentEndpoints.cs"] = (1, "Can flag of the list (the respond step compares persons through Distinct)"),
        ["TowageEndpoints.cs"] = (3, "Can flag of the list (APPROVE compares persons through Distinct); briefing acknowledgement and participant lookups by the exact account (after GO, readiness reads no acknowledgement)"),
        ["MaintenancePostponementEndpoints.cs"] = (1, "list query of postponements waiting for others; the decision compares persons through Distinct"),
        ["RiskAssessmentEndpoints.cs"] = (4, "Can flags of the list and acknowledgement lookups by the exact account; APPROVE compares persons through Distinct"),
        ["CrewRestRecordEndpoints.cs"] = (5, "NP-04: 'requested by you' and 'signed by you' display flags; the link query of the signer's own person (OwnPersons); the exception decision compares persons through Distinct; REST-BACKEND-20261224: 'granted by you' flag and reason visibility of the authorization list (granting needs a Master appointment, self-authorization is refused by person in the domain rule and the trigger)"),
        ["CrewWorkRestEndpoints.cs"] = (2, "'mine' display flag of a revision; VERIFY compares persons through Distinct; SEC-HARDENING 25.12.2026: the link query of the seafarer's own hours (OwnHours)"),
        ["SafetyRecordEndpoints.cs"] = (2, "the link query of the leader check; the DPA acknowledgement flag of a Master decision (after RELEASE, feeds nothing)"),
        ["SafetyInvestigationEndpoints.cs"] = (1, "the investigation author check kept as a first check; the closure compares persons through Distinct (Refusal, Judged)"),
        ["HumanReviewEndpoints.cs"] = (5, Receipt),
        ["QualifiedOwningDocumentReader.cs"] = (2, "settings memberships of the verifier and the qualifier (who holds the authority), not a separation of persons"),
        ["TugOwnedCapacity.cs"] = (4, "settings memberships of the qualifier and the verifier (who holds the authority), not a separation of persons"),
        ["RegulatoryQualificationEndpoints.cs"] = (6, Receipt + "; the policy's account-level first check (IN_FORCE then compares persons through Distinct); the owner membership"),
        ["HrEndpoints.ShiftCase.cs"] = (11, "the link register itself (which account is linked to which person); approval compares persons through ApprovalRefusal -> Distinct; QA8: the operator membership lookup of a former human account (historical link)"),
        ["SafetyEventReader.cs"] = (2, "IsReporter: visibility of the own report; decisions compare reporters by person (Reporters -> Distinct)"),
        ["DepartureReadinessEndpoints.cs"] = (2, "appointee membership of the Master and the decision receipt, by the exact account"),
    };

    [Fact]
    public void Every_raw_account_comparison_in_a_release_or_go_feed_file_is_listed_with_its_reason()
    {
        var files = Sites.Keys.Concat(["EmergencyReadinessReader.cs", "SafetyEventReader.cs", "PmsCommandCenterEndpoints.cs", "TugReadinessAssessor.cs", "DepartureReadinessEndpoints.cs"]).Distinct(StringComparer.Ordinal);
        var found = files.Select(f => (File: f, Count: RawAccount.Matches(File.ReadAllText(Path.Combine(ApiDirectory(), f))).Count(m => !m.Value.Contains("TenantId", StringComparison.Ordinal))))
            .Where(x => x.Count > 0).OrderBy(x => x.File, StringComparer.Ordinal).Select(x => $"{x.File} {x.Count}");
        Assert.Equal(RawAccountAllowed.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{x.Key} {x.Value.Count}"), found);
    }
}
