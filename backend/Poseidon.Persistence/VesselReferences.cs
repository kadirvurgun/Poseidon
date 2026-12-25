using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// DEF-GRID-20261215: "is this vessel used anywhere?" for the delete of a vessel entered by mistake. The list of places is read
// from the model, never kept by hand: every foreign key to Vessel and every other vessel id column (some records keep a vessel id
// without a foreign key). A new table is therefore covered the day it is mapped. The append-only audit trail, the security log
// and the command receipts describe what happened to the vessel; they are history, not use, and they stay after the delete.
// A column that can hold a vessel id under another name and without a foreign key is covered in Named or listed in NotUse with the
// reason. A model test fails on every such column that is in neither, so a new one has to be decided.
public static class VesselReferences
{
    private static readonly HashSet<Type> History = [typeof(AuditEvent), typeof(SecurityEvent), typeof(CommandReceipt), typeof(Vessel)];
    // A vessel id is unique among all records, so the id alone decides; the kind column beside it needs no test.
    private static readonly HashSet<(Type, string)> Named = [
        (typeof(ParameterRoot), "ScopeId"), // ScopeKind VESSEL: the parameters set for this vessel
        (typeof(TowagePlanDecision), "TugId"), (typeof(TugAssignmentResponse), "TugId"), (typeof(TugReadinessDecision), "TugId"), (typeof(ImportProvenance), "TargetId") ];
    public static readonly IReadOnlyDictionary<(Type Entity, string Property), string> NotUse = Reasons();
    private static Dictionary<(Type, string), string> Reasons()
    {
        var all = new Dictionary<(Type, string), string>();
        void Because(string reason, string property, params Type[] types) { foreach (var t in types) all.Add((t, property), reason); }
        const string receipt = "Answer kept for a repeated command: history of the command. The record it names carries its own vessel.", other = "Names a record of a closed set of kinds without the vessel.";
        Because(receipt, "ResourceId", typeof(ApplicabilityReceipt), typeof(AssuranceReceipt), typeof(CertificateCommandReceipt), typeof(ComplianceCommandReceipt), typeof(FieldOperationReceipt), typeof(ImportReconciliationReceipt),
            typeof(MembershipCommandReceipt), typeof(NotificationReceipt), typeof(PmsCommandReceipt), typeof(RiskCommandReceipt), typeof(SafetyEventReceipt), typeof(TechnicalRecordReceipt), typeof(TechnicalSupplyReceipt),
            typeof(TowageReceipt), typeof(TugOperationOfflineOutcome), typeof(TugReadinessReceipt), typeof(VoiceEventDraftReceipt));
        Because(receipt, "RecordId", typeof(DepartureReceipt), typeof(PilotProgramReceipt), typeof(PilotReceipt), typeof(RegulatoryReviewReceipt), typeof(TugReadinessReceipt));
        Because(other, "RecordId", typeof(CyberRevision), typeof(DailyOfflineEnrollment), typeof(DynamicFieldValueSet), typeof(InboxNotice), typeof(PilotChecklistLink), typeof(RecordCancellation), typeof(ShipOpsLifecycleEvent), typeof(DueNoticeEmission), typeof(ReadinessChange));
        Because("Names the company risk method or template the starter was copied into.", "TargetId", typeof(RiskStarterCopy));
        Because(other, "SubjectId", typeof(HrChecklist), typeof(HrStateChange), typeof(RewardEvent), typeof(WorkflowInstance));
        Because("Names a regulatory source or a service report.", "SourceId", typeof(ApplicabilityOverride), typeof(RecommendationReview), typeof(RegulatoryReviewItem));
        Because("Names a source, requirement, control or evidence of the pack.", "ResourceId", typeof(AuditPackItem));
        Because("Names the shift assignment this one was made from.", "OriginId", typeof(HrShiftAssignment));
        Because("Names the first revision of the definition.", "RootId", typeof(RewardDefinition));
        Because("Names the integration run whose finished event was delivered; delivery history of an outbound profile, never a vessel.", "SourceId", typeof(IntegrationProfileDelivery));
        Because("Names the VDR source package (PACKAGE) or the tug job (TUG_JOB) linked to the event; never a vessel.", "TargetId", typeof(VdrCaseLink));
        return all;
    }
    // Suffixes that can mean a vessel: a craft by another word, or a reference whose target depends on a kind.
    private static readonly string[] Suffixes = ["VesselId", "TugId", "ShipId", "BargeId", "CraftId", "FleetId", "UnitId", "ScopeId", "SubjectId", "ResourceId", "TargetId", "RecordId", "EntityId", "ObjectId",
        "ReferenceId", "RelatedId", "LinkedId", "ParentId", "SourceId", "RootId", "OriginId", "ContextId", "LocationId", "PlaceId", "HolderId"];
    private static readonly MethodInfo Probe = typeof(VesselReferences).GetMethod(nameof(Exists), BindingFlags.NonPublic | BindingFlags.Static)!;

    public sealed record Column(Type Entity, string Property, bool Nullable);

    public static IReadOnlyList<Column> Columns(IModel model) =>
        [.. model.GetEntityTypes().Where(e => !e.IsOwned() && !e.HasSharedClrType && e.FindPrimaryKey() != null && !History.Contains(e.ClrType))
            .SelectMany(e => e.GetForeignKeys().Where(f => f.PrincipalEntityType.ClrType == typeof(Vessel))
                .SelectMany(f => f.Properties.Where((_, i) => f.PrincipalKey.Properties[i].Name == nameof(Vessel.Id)))
                .Concat(e.GetProperties().Where(p => p.Name.EndsWith("VesselId", StringComparison.Ordinal) || Named.Contains((e.ClrType, p.Name))))
                .Where(p => p.ClrType == typeof(Guid) || p.ClrType == typeof(Guid?)).Distinct()
                .Select(p => new Column(e.ClrType, p.Name, p.ClrType == typeof(Guid?))))
            .OrderBy(c => c.Entity.Name, StringComparer.Ordinal).ThenBy(c => c.Property, StringComparer.Ordinal)];

    // The columns nobody decided on: the name allows a vessel, no foreign key says what they name, and they are neither covered nor listed.
    public static IReadOnlyList<Column> Undecided(IModel model)
    {
        var covered = Columns(model).ToHashSet();
        return [.. model.GetEntityTypes().Where(e => !e.IsOwned() && !e.HasSharedClrType && e.FindPrimaryKey() != null && !History.Contains(e.ClrType))
            .SelectMany(e => e.GetProperties().Where(p => (p.ClrType == typeof(Guid) || p.ClrType == typeof(Guid?)) && !p.IsForeignKey() && Suffixes.Any(s => p.Name.EndsWith(s, StringComparison.Ordinal)))
                .Select(p => new Column(e.ClrType, p.Name, p.ClrType == typeof(Guid?)))).Where(c => !covered.Contains(c) && !NotUse.ContainsKey((c.Entity, c.Property)))];
    }

    // Reads under the context's tenant filter; stops at the first use.
    public static async Task<bool> AnyAsync(PoseidonDbContext db, Guid vesselId, CancellationToken ct)
    {
        foreach (var column in Columns(db.Model))
            if (await (Task<bool>)Probe.MakeGenericMethod(column.Entity).Invoke(null, [db, column, vesselId, ct])!) return true;
        return false;
    }

    private static Task<bool> Exists<T>(PoseidonDbContext db, Column column, Guid id, CancellationToken ct) where T : class
    {
        Expression<Func<T, bool>> match = column.Nullable
            ? x => EF.Property<Guid?>(x, column.Property) == id
            : x => EF.Property<Guid>(x, column.Property) == id;
        return db.Set<T>().AsNoTracking().AnyAsync(match, ct);
    }
}
