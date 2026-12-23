using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// Source guard, not a database test: the decision list of the two-person rule for readiness (safety decision of 16.12.2026).
// One person alone never makes RELEASE or GO ask for less, and never clears an adverse state without verified work. Every set that a departure, crew, emergency,
// maintenance, weather or tug readiness reader reads stands here with the reason why that holds. A new set, or a new reader, fails until it has a decision.
[Trait("Requirement", "NP-01")]
public sealed class ReadinessReaderGuardTests
{
    // Held: ReadinessEasing keeps the stricter earlier state until a second person confirms. Approved: the content counts only after a second person decided.
    // Evidence: it can only fulfil a demand, and counts only as verified by another person. Fixed: it cannot be loosened, because of the reason given.
    private const string Held = "held until a second person confirms", Approved = "approved by a second person", Evidence = "evidence verified by another person", Fixed = "cannot loosen";
    private static readonly Dictionary<string, (string Decision, string Why)> Decisions = new(StringComparer.Ordinal)
    {
        // ---- Held by the one rule (ReadinessEasingPolicy.Kinds)
        ["MaintenancePlans"] = (Held, "MAINTENANCE_PLAN: dates, interval, trigger, criticality, job and equipment; judged at the time of reading; ends with verified work or a confirmation"),
        ["MaintenancePlanRevisions"] = (Held, "MAINTENANCE_PLAN: the pinned revision says for which equipment and job the verified work was"),
        ["Assets"] = (Held, "EQUIPMENT: a lower criticality; nothing else of the equipment removes a check, and equipment is never deleted"),
        ["MeasurementPoints"] = (Held, "MEASUREMENT_POINT: another code means other limits; kind, unit and precision are frozen after the first reading, the limits are server settings"),
        ["MeasurementReadings"] = (Held, "MEASUREMENT_POINT: a better reading after a warning or an alarm; a counter only goes up"),
        ["CriticalSpares"] = (Held, "CRITICAL_SPARE: see its revisions; a spare is never deleted and a retired one is still counted"),
        ["CriticalSpareRevisions"] = (Held, "CRITICAL_SPARE: minimum, criticality, unit and a count above what was expected"),
        ["CriticalSpareStockLinks"] = (Held, "CRITICAL_SPARE: linking replaces the declared count by the ledger; the lower one counts"),
        ["StockMovements"] = (Held, "CRITICAL_SPARE: more stock by adjustment, stocktake or transfer from elsewhere; a receipt needs an approved order"),
        ["CrewCompetenceRequirements"] = (Held, "CREW_REQUIREMENT: retired, weakened, narrowed or shortened; the earlier requirement is asked for as well"),
        ["SafetyEvents"] = (Held, "SAFETY_EVENT: a lower severity than before or than claimed, and a closure without investigation by the person who assessed it; only a draft is withdrawn"),
        ["SafetyEventTriages"] = (Held, "SAFETY_EVENT: append-only; the writers of the severity"),
        ["Vessels"] = (Held, "VESSEL_TYPE: another type makes type-scoped requirements stop; the earlier type is judged as well. The rest is scope only"),
        ["VesselTypes"] = (Held, "VESSEL_TYPE: another code of a type is a change of every vessel with that type"),
        ["ReadinessChanges"] = (Held, "the rule itself: append-only, guarded in the database"),
        ["ReadinessConfirmations"] = (Held, "the rule itself: append-only; the database refuses every account of a person who made the change, and an account without a person link cannot confirm"),
        ["RegulatoryFactAttestations"] = (Held, "REGULATORY_FACT: a profile fact attested by one person that makes a rule NOT_APPLICABLE makes the evaluation stale (ATTESTATION_WAITS_FOR_SECOND_PERSON) until a second person confirms; a fact that makes a rule apply needs nobody"),
        // ---- Held by the older rule for defects, with the same comparison of persons
        ["Defects"] = (Held, "DefectLifecyclePolicy.Lowered: a lower criticality waits for the assessment of another person; a critical, high or unknown defect cannot be cancelled (RecordCancellationPolicy)"),
        ["DefectRevisions"] = (Held, "DefectLifecyclePolicy.Lowered: append-only; every earlier criticality is compared"),
        ["DefectLifecycles"] = (Evidence, "a defect counts as closed only for that revision of the declaration and only while the verifier, the effectiveness reviewer and the closer are persons resolved by approved links and none of them is the person of an account that recorded a corrective action (PersonAccounts.Distinct at the step, PersonAccounts.Counter in the reader, safety QA6)"),
        ["DefectLifecycleRecords"] = (Evidence, "append-only steps of that lifecycle"),
        // ---- Counts only after a second person decided
        ["CompanyRules"] = (Approved, "weather limits, hours of rest, drill intervals, certificate list and severity policy: a second person approves; without an approved rule the answer is unknown"),
        ["TenantDefinitions"] = (Approved, "the severity policy: a second person publishes it, also where the tenant lets its administrator approve alone; otherwise every high event blocks"),
        ["TugAssignmentProposals"] = (Approved, "one person proposes, the Tug Master accepts; compared by person"),
        ["TugJobs"] = (Approved, "a changed request (bollard pull, area, operation, times) makes the proposal stale: it needs a new proposal and a new acceptance"),
        ["TowagePlans"] = (Approved, "the Tug Master approves what another person wrote; an amendment opens it again"),
        ["RiskAssessments"] = (Approved, "counts only approved by another person than its author; an amendment opens it again"),
        ["MaintenancePostponements"] = (Approved, "another person decides, compared by person, and a postponement never lifts a due state"),
        ["CertificateSupersessions"] = (Approved, "the renewal workflow separates who prepares and who verifies the successor (certificates module)"),
        ["RuleRevisions"] = (Approved, "regulatory rules count only admitted by the human review of another person"), ["RuleDrafts"] = (Approved, "see RuleRevisions"),
        ["RegulatoryDrafts"] = (Approved, "see RuleRevisions"), ["RegisterDrafts"] = (Approved, "see RuleRevisions"), ["EvaluationRules"] = (Approved, "pins of the reviewed rules of one evaluation"),
        ["RegulatoryQualificationHeads"] = (Approved, "a qualification is given by an appointed authority, not by the author"), ["RegulatoryQualificationEvents"] = (Approved, "append-only events of that qualification"),
        ["EvaluationQualifications"] = (Approved, "see RegulatoryQualificationHeads"),
        // ---- Evidence: can only fulfil a demand, and only verified by another person
        ["Credentials"] = (Evidence, "another person verified exactly this revision, compared by person; never the holder, with any account; an edit or a missing certificate is a gap"),
        // STCW-01/02 (merged 23.12.2026): documents belong to the person; QA8 is applied in CrewEligibilityEvaluator to the person credential as well.
        ["PersonCredentials"] = (Evidence, "a person's document counts only Verified on its current revision, and only while the latest verifier and every declarer (revision writers, creator, submitter) are distinct persons resolved by approved links and the verifier is not the holder; drafts, cancelled and superseded records are no evidence"),
        ["PersonCredentialRevisions"] = (Evidence, "append-only; the declarers of a person credential"), ["PersonCredentialVerifications"] = (Evidence, "append-only; the latest decision names the verifier"),
        ["CredentialTypes"] = (Approved, "STCW-02: the endorsement need counts only from a published (Active) document type, which its writer cannot publish; without a published type the need stays unknown"),
        ["CrewCompetenceRecords"] = (Evidence, "another person signed exactly this revision off, compared by person; never the person it is about, ended links count"), ["CrewCompetenceSignOffs"] = (Evidence, "append-only; the latest counts"),
        ["CrewDutyLedgers"] = (Evidence, "hours count only verified by a person who wrote none of them, compared by person; a missing record is unknown"), ["CrewDutyLedgerRevisions"] = (Evidence, "append-only; the writers of the record"),
        ["SafetyRecords"] = (Evidence, "muster lists and drills count only approved or reviewed by another person; removed findings stay a question"), ["SafetyRecordRevisions"] = (Evidence, "append-only; earlier findings are compared"),
        ["TugWeatherRecords"] = (Evidence, "a record counts only verified; bad weather leaves only when another person confirms, compared by person, and who took part gives no GO"), ["TugWeatherRevisions"] = (Evidence, "append-only, guarded in the database"),
        ["TowEquipmentItems"] = (Evidence, "every change needs the verification of the Chief Engineer, who wrote no revision, compared by person; the list of kinds is fixed in code"), ["TowEquipmentRevisions"] = (Evidence, "append-only; the writers"),
        ["TowEquipmentVerifications"] = (Evidence, "append-only; counts for one revision only"),
        ["WorkOrderExecutions"] = (Evidence, "verified by another person than everyone who did the work, compared by person, by an account with a person link; spares it used count after a return; a released order cannot be cancelled"), ["WorkOrderExecutionRevisions"] = (Evidence, "append-only; doers and verifier are compared by person"),
        ["WorkOrderRevisions"] = (Evidence, "append-only; pins the plan revision of the work"),
        ["VesselCertificates"] = (Evidence, "Verified is refused (409) to the same person as anyone who wrote any revision of the certificate, ended links and a second account of one person count, and to an account without a person link; a verification pins the revision; an edit, an expiry or a withheld one blocks; which certificates must exist says an approved company rule"), ["VesselCertificateRevisions"] = (Evidence, "append-only"),
        ["CertificateAssertionHeads"] = (Evidence, "the verification by an appointed person who is not the same person as anyone who wrote any revision of that certificate (ended links count; two accounts of one person count) and who has a person link"), ["CertificateAssertionEvents"] = (Evidence, "append-only events of that verification"),
        ["ControlEvidenceHeads"] = (Evidence, "minimum manning, capability and condition documents count only reviewed by another person; a withdrawn one proves nothing"), ["ControlEvidenceRevisions"] = (Evidence, "append-only"),
        ["ControlEvidenceEdges"] = (Evidence, "links of one evidence revision"), ["ControlEvidenceRequirements"] = (Evidence, "requirements of one evidence revision"),
        ["HumanReviewHeads"] = (Evidence, "the review by another person, compared by person both ways (PersonAccounts.Distinct at VERIFIED, PersonAccounts.Counted in the readers, safety QA6)"), ["HumanReviewEvents"] = (Evidence, "append-only events of that review"), ["OperationEquipmentBindings"] = (Evidence, "says which document kind a reviewed revision is"),
        ["ApplicabilityEvaluations"] = (Evidence, "the calculated result that a review pins"), ["EvaluationOwningReferences"] = (Evidence, "what that result read"),
        ["TugDraftPlanTugs"] = (Evidence, "append-only tugs of one plan revision; they count only for the revision that a reviewed document pins, and a tug the reader may not see withholds the document"),
        ["RegulatoryDraftRevisions"] = (Evidence, "append-only profile snapshots that an evaluation pins; a newer profile or a changed construction file makes the pinned evaluation stale, and the evaluation counts only reviewed by another person"),
        ["TugCapabilityBindings"] = (Evidence, "binds a reviewed capability document to the tug; without it the margin is unknown"), ["TugProfiles"] = (Evidence, "pinned by revision in the reviewed capability document"), ["TugDraftPlans"] = (Evidence, "pinned by a reviewed document"),
        ["TowageBriefings"] = (Evidence, "issued by the Tug Master; an amendment opens it again"), ["TowageBriefingAcknowledgements"] = (Evidence, "every participant for himself"), ["RiskAssessmentAcknowledgements"] = (Evidence, "every participant for himself"),
        // ---- Cannot be loosened
        ["CrewAssignments"] = (Fixed, "the number of people and their positions come from the reviewed minimum manning document, and everyone who counts needs the own verified certificates: taking somebody off only opens a gap"),
        ["CrewPositions"] = (Fixed, "positions come from the server configuration, not from a user"),
        ["AssetRevisions"] = (Fixed, "append-only; only says when the equipment changed, and a later change makes an earlier verification stop counting"),
        ["MaintenanceJobs"] = (Fixed, "append-only names; a plan that gets another job is held with the plan"),
        ["MaintenanceObservations"] = (Fixed, "append-only and pinned by the plan; another observation is a change of the plan"),
        ["MaintenanceObservationRevocations"] = (Fixed, "a revoked observation makes the plan unclear, never not due"),
        ["VesselProfileFieldSources"] = (Fixed, "append-only declarations; they only report conflicts and are never a verification"),
        ["CrewSafeManningDecisions"] = (Fixed, "append-only; an accepted deviation is bound to one result and stays a condition, it is never ready"),
        ["FileStages"] = (Fixed, "whether this reader may open the file; a withheld or missing file is a gap"), ["StoredFiles"] = (Fixed, "see FileStages"),
        ["TugAssignments"] = (Fixed, "no command writes it (imported observations); a recorded assignment only adds a conflict that needs review, and a changed one makes a pinned document stale through its hash"),
        ["EvaluationUpstreamReferences"] = (Fixed, "written while an evaluation is recorded: which upstream evaluation it read; no answer decides with it"),
        ["HrPersonAccounts"] = (Fixed, "only says that two accounts are one person; ended links count too, and approving one needs another person"),
        // ---- Read for the record, not for the answer
        ["DepartureDecisions"] = (Fixed, "the decisions already given"), ["DepartureReceipts"] = (Fixed, "repeated requests"), ["TugReadinessDecisions"] = (Fixed, "the decisions already given"), ["TugReadinessReceipts"] = (Fixed, "repeated requests"),
        ["TowageReceipts"] = (Fixed, "repeated requests"), ["CertificateCommandReceipts"] = (Fixed, "repeated requests"), ["TechnicalSupplyReceipts"] = (Fixed, "repeated requests"),
        ["TechnicalRequisitions"] = (Fixed, "only adds that a requisition is open"), ["TechnicalRequisitionRevisions"] = (Fixed, "the requisition module"),
        ["MocRecords"] = (Fixed, "the module of own fields: which records have one"), ["DynamicFieldValues"] = (Fixed, "values of own fields; no readiness answer reads them"), ["DynamicFieldUses"] = (Fixed, "which own fields are in use"),
        ["PartCatalogItems"] = (Fixed, "the stock module: names and units; a spare is linked only with the same unit"), ["StockLevels"] = (Fixed, "the stock module: its limits are not those of a critical spare"), ["StockLocations"] = (Fixed, "the stock module: names"),
        ["WorkOrders"] = (Fixed, "the stock and postponement modules: links only"), ["MeasurementPointRevisions"] = (Fixed, "append-only history"),
        ["SafetyActions"] = (Fixed, "the safety module: what blocks a closure"), ["SafetyActionSteps"] = (Fixed, "the safety module"), ["SafetyEventIdentities"] = (Fixed, "the safety module: the reporter never confirms"), ["SafetyEventMessages"] = (Fixed, "the safety module"),
        ["SafetyInvestigations"] = (Fixed, "the safety module: approved by another person than its authors"), ["SafetyInvestigationDecisions"] = (Fixed, "the safety module"),
    };

    // Every file that a readiness answer is read with. Modules stand here with the whole file, so a new reader inside one is seen too.
    // NP-01 QA4: also every helper file that a reader calls (contexts, commands, conflicts, planning evidence, observations); the guard follows every class of the API that a file here names.
    private static readonly string[] Files = ["DepartureReadinessEndpoints.cs", "TugReadinessEndpoints.cs", "TugReadinessAssessor.cs", "TugReadinessConsumer.cs", "TugReadinessCommon.cs", "TugCrewReadinessReader.cs", "TugCrewEligibilityAdapter.cs", "TugOwnedCapacity.cs",
        "TugWeatherReader.cs", "TugWeatherEndpoints.cs", "TowageCommon.cs", "CrewEligibilityEvaluator.cs", "CrewWorkRestEndpoints.cs", "EmergencyReadinessReader.cs", "MaintenanceCurrentReader.cs", "MeasurementPointEndpoints.cs", "MaintenanceObservationEndpoints.cs",
        "MaintenancePostponementEndpoints.cs", "PmsCommandCenterEndpoints.cs", "PmsCommandCenterSources.cs", "CriticalSpareEndpoints.cs", "StockEndpoints.cs", "DefectLifecycleEndpoints.cs", "SafetyEventReader.cs", "CompanyRuleEndpoints.cs", "DataTrustEndpoints.cs",
        "CertificateReader.cs", "CertificateAssertions.cs", "QualifiedOwningDocumentReader.cs", "QualifiedRoleCriteriaReader.cs", "QualifiedControlContext.cs", "ReadinessEasing.cs", "TenantDefinitionEndpoints.cs",
        "ComplianceInputContext.cs", "CrewEligibilityObservation.cs", "CurrentRegulatoryContext.cs", "OperationEquipmentCommands.cs", "OperationEquipmentContext.cs", "TugOperationalConflicts.cs", "TugPlanningEvidence.cs", "PersonCredentialFacts.cs"];
    // What the files above name besides themselves, and why nothing is read there that decides. Each name is a class of the API; its file is not followed.
    private static readonly Dictionary<string, string> Elsewhere = new(StringComparer.Ordinal)
    {
        ["ActorResolver"] = "who is signed in, and the role context from the server configuration", ["ICrewEligibilityEvaluator"] = "the interface of the evaluator in the list", ["SafetyEventFileEndpoints"] = "who may upload a file",
        ["CrewAuthorityResolver"] = "appointments from the server configuration", ["CertificateRenewalEndpoints"] = "whether the account is a human", ["SafetyRecordEndpoints"] = "parses content that was read before, and rights",
        ["WorkOrderEndpoints"] = "rights", ["WorkOrderExecutionEndpoints"] = "parses content that was read before, and the current executions (WorkOrderExecutions)", ["TechnicalEndpoints"] = "eligible roles from the server configuration, and rights", ["CrewComplianceEndpoints"] = "rights",
        ["CredentialEndpoints"] = "rights", ["ControlEvidenceEndpoints"] = "rights", ["TugEndpoints"] = "configuration", ["TugAssignmentEndpoints"] = "shape of the answer", ["StandardReportEndpoints"] = "name of a verification state", ["RiskAssessmentEndpoints"] = "rights",
        ["HumanReviewEndpoints"] = "rights and parsing: which review revisions this reader may see", ["DefectEndpoints"] = "rights", ["DefectAssetContextReader"] = "rights", ["RegulatoryQualificationEndpoints"] = "parsing of reviewed content",
        ["AssuranceCommands"] = "the refusal and the JSON shape", ["CertificateEndpoints"] = "the signed-in actor, the clock, paging and the refusal", ["CompetencePoolEndpoints"] = "whether a reason is given",
        ["CrewFilePolicy"] = "whether a file is still current for this reader", ["CrewPlanningEndpoints"] = "rights and the crew list of the hours page, not a readiness answer", ["DailyOperationsEndpoints"] = "whether a supplier reference exists when a spare is saved",
        ["ManagementReviewEndpoints"] = "who may be named, from the server configuration", ["MocEndpoints"] = "rights", ["ObservationArea"] = "names of telemetry areas", ["OperationalTelemetry"] = "freshness metrics",
        ["OperationVesselList"] = "query parameters and the vessels this reader may see", ["ParameterEndpoints"] = "rights", ["PmsCommands"] = "the signed-in actor, the vessel scope, the clock, the audit and the command frame",
        ["PmsOutcome"] = "the result of a command", ["ReferenceText"] = "the wording of a refusal", ["RiskCommands"] = "the signed-in actor, the vessel scope, the clock, the audit, the command frame and the authors of a draft",
        ["RiskOutcome"] = "the result of a command", ["SafetyEventCommands"] = "the signed-in actor, the vessel scope, the clock and the audit", ["SupplyAccess"] = "rights and the answer frame of the stock pages",
        ["SystemAdministration"] = "lets an administrator approve alone only kinds that no readiness answer reads (CompanyRulePolicy and TenantDefinitionPolicy SecondPersonOnly)", ["TechnicalOutcome"] = "the result of a command",
        ["TechnicalRecordCommands"] = "the audit, the clock, the read gate and the command frame", ["TenantPeople"] = "whether an identity in the server configuration is trusted",
    };
    private static readonly HashSet<string> Sets = [.. typeof(PoseidonDbContext).GetProperties().Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>)).Select(p => p.Name)];
    private static readonly Regex Read = new(@"\b(?:db|Db)\s*\.\s*([A-Z]\w+)", RegexOptions.Compiled);
    // Any class of the API named as Class.Member (also SpareLedger, *Context, *Commands, *Conflicts ...), not a member of an object (x.Row.Id).
    private static readonly Regex Named = new(@"(?<![\w.])([A-Z]\w*)\s*\.\s*[A-Z]", RegexOptions.Compiled);
    private static readonly Regex Declared = new(@"\b(?:class|record|interface|struct|enum)\s+([A-Z]\w+)", RegexOptions.Compiled);

    [Fact]
    public void Every_set_that_a_readiness_reader_reads_has_a_decision()
    {
        var found = Files.SelectMany(f => Found(Source(f)).Select(s => (Set: s, File: f))).ToLookup(x => x.Set, x => x.File);
        Assert.True(found.Count > 60, "The guard reads the readers.");
        var wrong = found.Where(s => !Decisions.ContainsKey(s.Key)).Select(s => $"{s.Key}: read in {string.Join(", ", s.Distinct())}, no decision").Concat(Decisions.Keys.Where(k => !found.Contains(k)).Select(k => k + ": no such read any more")).ToArray();
        Assert.True(wrong.Length == 0, "Can one person alone loosen this? Hold it (ReadinessEasing) or say why not:\n" + string.Join("\n", wrong));
        Assert.All(Decisions.Values, d => { Assert.Contains(d.Decision, new[] { Held, Approved, Evidence, Fixed }); Assert.True(d.Why.Length > 3); });
    }

    [Fact]
    public void A_reader_names_no_class_that_the_guard_does_not_know()
    {
        var api = Directory.EnumerateFiles(Path.Combine(Root(), "backend", "Poseidon.Api"), "*.cs").SelectMany(f => Declared.Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)).ToHashSet();
        var known = Files.SelectMany(f => Declared.Matches(Source(f)).Select(m => m.Groups[1].Value)).ToHashSet();
        var wrong = Files.SelectMany(f => Named.Matches(Source(f)).Select(m => m.Groups[1].Value).Distinct().Where(n => api.Contains(n) && !known.Contains(n) && !Elsewhere.ContainsKey(n)).Select(n => $"{f}: {n}")).ToArray();
        Assert.True(wrong.Length == 0, "Add the file of this class to the guard, or say why nothing is decided there:\n" + string.Join("\n", wrong));
        var stale = Elsewhere.Keys.Where(n => !api.Contains(n) || known.Contains(n) || !Files.Any(f => Regex.IsMatch(Source(f), $@"(?<![\w.]){n}\s*\.\s*[A-Z]"))).ToArray();
        Assert.True(stale.Length == 0, "Named nowhere any more, or its file is in the guard: " + string.Join(", ", stale));
    }

    [Fact]
    public void The_guard_follows_helper_classes() => Assert.Equal(["CurrentRegulatoryContext", "SpareLedger"],
        Named.Matches("var l = SpareLedger.Read(db); var r = plan.Row.Id; await CurrentRegulatoryContext.Stale(db);").Select(m => m.Groups[1].Value).Order());

    // Every kind that the rule knows is written by a command and read by a reader.
    [Fact]
    public void Every_held_kind_is_written_and_read()
    {
        var api = string.Join("\n", Directory.EnumerateFiles(Path.Combine(Root(), "backend", "Poseidon.Api"), "*.cs").Select(File.ReadAllText));
        foreach (var kind in typeof(Poseidon.Domain.ReadinessEasingPolicy).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral && Poseidon.Domain.ReadinessEasingPolicy.Kinds.Contains(f.GetRawConstantValue())).Select(f => f.Name))
        {
            Assert.Matches($@"ReadinessEasing\.Note\([^;]*ReadinessEasingPolicy\.{kind}\b", api); Assert.Matches($@"Pending\(db, ?vessel, ?ReadinessEasingPolicy\.{kind}\b", api);
        }
    }

    [Fact]
    public void The_guard_sees_a_new_set() => Assert.Equal(["Defects", "Voyages"], Found("var a = await db.Voyages.AnyAsync(ct); var b = c.Db.Defects.Where(x => true); db.SaveChangesAsync(ct);").Order());

    private static IEnumerable<string> Found(string text) => Read.Matches(text).Select(m => m.Groups[1].Value).Where(Sets.Contains).Distinct();
    private static string Source(string file) => File.ReadAllText(Path.Combine(Root(), "backend", "Poseidon.Api", file));
    private static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Directory.Packages.props"))) root = root.Parent;
        Assert.NotNull(root); return root!.FullName;
    }
}
