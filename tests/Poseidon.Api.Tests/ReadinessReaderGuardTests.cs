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
        ["ReadinessConfirmations"] = (Held, "the rule itself: append-only; the database refuses every account of a person who made the change"),
        // ---- Held by the older rule for defects, with the same comparison of persons
        ["Defects"] = (Held, "DefectLifecyclePolicy.Lowered: a lower criticality waits for the assessment of another person; a critical, high or unknown defect cannot be cancelled (RecordCancellationPolicy)"),
        ["DefectRevisions"] = (Held, "DefectLifecyclePolicy.Lowered: append-only; every earlier criticality is compared"),
        ["DefectLifecycles"] = (Evidence, "a defect counts as closed only after the verification and the closure by another person, for that revision of the declaration"),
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
        ["Credentials"] = (Evidence, "another person verified exactly this revision, compared by person; an edit or a missing certificate is a gap"),
        ["CrewCredentialAssertions"] = (Evidence, "append-only; counts while the appointment of the verifier lasts"),
        ["CrewCompetenceRecords"] = (Evidence, "another person signed exactly this revision off, compared by person"), ["CrewCompetenceSignOffs"] = (Evidence, "append-only; the latest counts"),
        ["CrewDutyLedgers"] = (Evidence, "hours count only verified by a person who wrote none of them, compared by person; a missing record is unknown"), ["CrewDutyLedgerRevisions"] = (Evidence, "append-only; the writers of the record"),
        ["SafetyRecords"] = (Evidence, "muster lists and drills count only approved or reviewed by another person; removed findings stay a question"), ["SafetyRecordRevisions"] = (Evidence, "append-only; earlier findings are compared"),
        ["TugWeatherRecords"] = (Evidence, "a record counts only verified; bad weather leaves only when another person confirms, compared by person, and who took part gives no GO"), ["TugWeatherRevisions"] = (Evidence, "append-only, guarded in the database"),
        ["TowEquipmentItems"] = (Evidence, "every change needs the verification of the Chief Engineer, who wrote no revision, compared by person; the list of kinds is fixed in code"), ["TowEquipmentRevisions"] = (Evidence, "append-only; the writers"),
        ["TowEquipmentVerifications"] = (Evidence, "append-only; counts for one revision only"),
        ["WorkOrderExecutions"] = (Evidence, "verified by another person than everyone who did the work; a released order cannot be cancelled"), ["WorkOrderExecutionRevisions"] = (Evidence, "append-only; doers and verifier are compared by person"),
        ["WorkOrderRevisions"] = (Evidence, "append-only; pins the plan revision of the work"),
        ["VesselCertificates"] = (Evidence, "a verification pins the revision; an edit, an expiry or a withheld one blocks; which certificates must exist says an approved company rule"), ["VesselCertificateRevisions"] = (Evidence, "append-only"),
        ["CertificateAssertionHeads"] = (Evidence, "the verification by an appointed person"), ["CertificateAssertionEvents"] = (Evidence, "append-only events of that verification"),
        ["ControlEvidenceHeads"] = (Evidence, "minimum manning, capability and condition documents count only reviewed by another person; a withdrawn one proves nothing"), ["ControlEvidenceRevisions"] = (Evidence, "append-only"),
        ["ControlEvidenceEdges"] = (Evidence, "links of one evidence revision"), ["ControlEvidenceRequirements"] = (Evidence, "requirements of one evidence revision"),
        ["HumanReviewHeads"] = (Evidence, "the review by another person"), ["HumanReviewEvents"] = (Evidence, "append-only events of that review"), ["OperationEquipmentBindings"] = (Evidence, "says which document kind a reviewed revision is"),
        ["ApplicabilityEvaluations"] = (Evidence, "the calculated result that a review pins"), ["EvaluationOwningReferences"] = (Evidence, "what that result read"),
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
    private static readonly string[] Files = ["DepartureReadinessEndpoints.cs", "TugReadinessEndpoints.cs", "TugReadinessAssessor.cs", "TugReadinessConsumer.cs", "TugReadinessCommon.cs", "TugCrewReadinessReader.cs", "TugCrewEligibilityAdapter.cs", "TugOwnedCapacity.cs",
        "TugWeatherReader.cs", "TugWeatherEndpoints.cs", "TowageCommon.cs", "CrewEligibilityEvaluator.cs", "CrewWorkRestEndpoints.cs", "EmergencyReadinessReader.cs", "MaintenanceCurrentReader.cs", "MeasurementPointEndpoints.cs", "MaintenanceObservationEndpoints.cs",
        "MaintenancePostponementEndpoints.cs", "PmsCommandCenterEndpoints.cs", "PmsCommandCenterSources.cs", "CriticalSpareEndpoints.cs", "StockEndpoints.cs", "DefectLifecycleEndpoints.cs", "SafetyEventReader.cs", "CompanyRuleEndpoints.cs", "DataTrustEndpoints.cs",
        "CertificateReader.cs", "CertificateAssertions.cs", "QualifiedOwningDocumentReader.cs", "QualifiedRoleCriteriaReader.cs", "QualifiedControlContext.cs", "ReadinessEasing.cs", "TenantDefinitionEndpoints.cs"];
    // What the two gates and the readers name besides these files, and why nothing is read there that decides.
    private static readonly Dictionary<string, string> Elsewhere = new(StringComparer.Ordinal)
    {
        ["ActorResolver"] = "who is signed in", ["ICrewEligibilityEvaluator"] = "the interface of the evaluator in the list", ["SafetyEventFileEndpoints"] = "who may open a file", ["CrewAuthorityResolver"] = "appointments from the server configuration", ["CertificateRenewalEndpoints"] = "whether the account is a human", ["SafetyRecordEndpoints"] = "parses content that was read before",
        ["WorkOrderEndpoints"] = "rights", ["WorkOrderExecutionEndpoints"] = "parses content that was read before, and the current executions (WorkOrderExecutions)", ["TechnicalEndpoints"] = "eligible roles from the server configuration", ["CrewComplianceEndpoints"] = "rights",
        ["CredentialEndpoints"] = "rights", ["ControlEvidenceEndpoints"] = "rights", ["TugEndpoints"] = "configuration", ["TugAssignmentEndpoints"] = "shape of the answer", ["StandardReportEndpoints"] = "name of a verification state", ["RiskAssessmentEndpoints"] = "rights",
        ["HumanReviewEndpoints"] = "rights and parsing", ["DefectEndpoints"] = "rights", ["DefectAssetContextReader"] = "rights", ["RegulatoryQualificationEndpoints"] = "parsing of reviewed content",
    };
    private static readonly HashSet<string> Sets = [.. typeof(PoseidonDbContext).GetProperties().Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(DbSet<>)).Select(p => p.Name)];
    private static readonly Regex Read = new(@"\b(?:db|Db)\s*\.\s*([A-Z]\w+)", RegexOptions.Compiled);
    private static readonly Regex Named = new(@"\b([A-Z]\w*(?:Reader|Endpoints|Assessor|Consumer|Evaluator|Resolver))\s*\.\s*[A-Z]", RegexOptions.Compiled);
    private static readonly string[] Gates = ["DepartureReadinessEndpoints.cs", "TugReadinessEndpoints.cs", "TugReadinessAssessor.cs", "TugReadinessConsumer.cs", "TugCrewReadinessReader.cs", "CrewEligibilityEvaluator.cs", "EmergencyReadinessReader.cs", "MaintenanceCurrentReader.cs",
        "PmsCommandCenterEndpoints.cs", "PmsCommandCenterSources.cs", "TugWeatherReader.cs", "TowageCommon.cs", "SafetyEventReader.cs", "CertificateReader.cs", "ReadinessEasing.cs"];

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
    public void A_gate_names_no_reader_that_the_guard_does_not_know()
    {
        var known = Files.SelectMany(f => Regex.Matches(Source(f), @"\b(?:class|record|interface)\s+([A-Z]\w+)").Select(m => m.Groups[1].Value)).ToHashSet();
        var wrong = Gates.SelectMany(f => Named.Matches(Source(f)).Select(m => m.Groups[1].Value).Distinct().Where(n => !known.Contains(n) && !Elsewhere.ContainsKey(n)).Select(n => $"{f}: {n}")).ToArray();
        Assert.True(wrong.Length == 0, "Add the file of this reader to the guard, or say why nothing is decided there:\n" + string.Join("\n", wrong));
    }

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
