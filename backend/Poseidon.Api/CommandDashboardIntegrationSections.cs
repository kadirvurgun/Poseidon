using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SCREENS-INTEGRATION (63.02 §3, §6 and §9-12): definitions, and the exchange records other modules already hold, with the read rule of each
// owner. A row is a stored record; nothing here is a delivery, a retry, a connection or a health result of an outside system.
internal sealed partial class CommandDashboardReader
{
    private static CommandRowFact Number(string key, long value) => new(key, value.ToString(CultureInfo.InvariantCulture));

    // Definitions belong to a company, so the vessel filter does not apply. The reason says that the definition is not in use.
    private Task<CommandSectionDto> Definitions(CommandSectionDefinition d, string kind, string path)
    {
        var rows = IntegrationDefinitionEndpoints.Visible(db, actor, kind).AsNoTracking();
        return Rows(d, [], rows.Select(x => x.Id), rows.OrderByDescending(x => x.SavedAt).ThenBy(x => x.Id).Select(x => new { x.Id, x.Code, x.VersionNo, x.State, x.SavedAt, Active = db.IntegrationActivations.Any(a => (a.ConnectorId == x.Id || a.MappingId == x.Id) && a.State == IntegrationRuntime.Active) }),
            x => new(d.Key, "IntegrationDefinition", x.Id, null, string.Create(CultureInfo.InvariantCulture, $"{x.Code} v{x.VersionNo}"), null, x.State, null, null, x.SavedAt, x.Active ? [] : ["CONNECTION_NOT_CONFIGURED"], $"{path}?id={x.Id}"));
    }

    // Runs of approved connectors. waiting: staged or prepared data, an export with an unknown result, or a failed run that nobody repeated.
    private Task<CommandSectionDto> ConnectorRuns(CommandSectionDefinition d, bool waiting)
    {
        string[] open = [IntegrationRuntime.Staged, IntegrationRuntime.Prepared, IntegrationRuntime.Unknown]; var runs = IntegrationRunEndpoints.Runs(db, actor).Where(r => selected == null || r.VesselId == selected);
        var shown = waiting ? runs.Where(r => open.Contains(r.State) || r.State == IntegrationRuntime.DeadLetter && !r.DryRun && !db.IntegrationRuns.Any(n => n.ActivationId == r.ActivationId && n.CreatedAt > r.CreatedAt)) : runs;
        return Rows(d, [], runs.Select(r => r.Id), shown.Join(db.IntegrationActivations, r => r.ActivationId, a => a.Id, (r, a) => new { r.Id, r.VesselId, a.ConnectorId, a.Category, r.State, r.ErrorCode, r.CreatedAt, r.TotalRows, r.MappedRows, r.Attempts })
                .Join(db.IntegrationDefinitions, x => x.ConnectorId, c => c.Id, (x, c) => new { Run = x, c.Code }).OrderByDescending(x => x.Run.CreatedAt).ThenBy(x => x.Run.Id).AsNoTracking(),
            x => new(d.Key, "IntegrationRun", x.Run.Id, x.Run.VesselId, x.Code, x.Run.Category, x.Run.State, null, null, x.Run.CreatedAt, x.Run.ErrorCode == null ? [] : ["INTEGRATION_" + x.Run.ErrorCode], $"/app/connector-catalog?run={x.Run.Id}")
            { Facts = [Number("row_count", x.Run.TotalRows), Number("attempts", x.Run.Attempts)] });
    }

    // Files the caller uploaded in this session; the import screen shows the same list for one vessel.
    private Task<CommandSectionDto> ImportBatches(CommandSectionDefinition d)
    {
        var rows = ImportEndpoints.Own(http, db, all);
        return Rows(d, all, rows.Select(x => x.VesselId), rows.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Select(x => new { x.Id, x.VesselId, x.Category, x.State, x.RowCount, x.CreatedAt, x.CommittedAt }),
            x => new(d.Key, "ImportBatch", x.Id, x.VesselId, Short(x.Id), x.Category, x.State switch { "Uploaded" => "UPLOADED", "MappingDraft" => "MAPPING_DRAFT", "Previewed" => "PREVIEWED", "Committed" => "IMPORT_COMMITTED", _ => "UNKNOWN" },
                null, null, x.CreatedAt, [], $"/app/excel-migration/{x.VesselId}") { Facts = [Number("row_count", x.RowCount), .. Times(("committed_at", x.CommittedAt))] });
    }

    private Task<CommandSectionDto> ReconciliationHistory(CommandSectionDefinition d)
    {
        var rows = db.ReconciliationReports.AsNoTracking().Where(r => all.Contains(r.VesselId));
        return Rows(d, all, rows.Select(r => r.VesselId), rows.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Select(r => new { r.Id, r.VesselId, r.State, r.CreatedAt }),
            r => new(d.Key, "ReconciliationReport", r.Id, r.VesselId, Short(r.Id), null, r.State, null, null, r.CreatedAt, [], $"/app/data-reconciliation/{r.VesselId}?report={r.Id}"));
    }

    private Task<CommandSectionDto> AssuranceImportHistory(CommandSectionDefinition d)
    {
        var rows = db.AssuranceImports.AsNoTracking().Where(i => all.Contains(i.VesselId));
        return Rows(d, all, rows.Select(i => i.VesselId), rows
                .Join(db.AssuranceInspections.AsNoTracking(), i => new { i.VesselId, Id = i.InspectionId }, x => new { x.VesselId, x.Id }, (i, x) => new { i.Id, i.VesselId, i.InspectionId, i.State, i.ImportedAt, i.DecidedAt, x.ReferenceNo })
                .OrderByDescending(x => x.ImportedAt).ThenBy(x => x.Id),
            x => new(d.Key, "AssuranceImport", x.Id, x.VesselId, x.ReferenceNo, null, x.State, null, null, x.ImportedAt, [], $"/app/industry-assurance?vessel={x.VesselId}&inspection={x.InspectionId}") { Facts = Times(("decided_at", x.DecidedAt)) });
    }

    // Accepting an invitation is not a delivery state: the row says what the mail service answered, never that a person read the message.
    private Task<CommandSectionDto> DeliveryHistory(CommandSectionDefinition d)
    {
        var rows = db.InvitationDeliveries.AsNoTracking();
        return Rows(d, [], rows.Select(x => x.Id), rows.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Select(x => new { x.Id, x.MembershipId, x.State, x.Attempts, x.LastErrorCode, x.CreatedAt, x.CompletedAt }),
            x => new(d.Key, "InvitationDelivery", x.Id, null, Short(x.MembershipId), null, x.State, null, null, x.CreatedAt, x.LastErrorCode == null ? [] : [x.LastErrorCode.ToUpperInvariant()], $"/app/user-admin/{x.MembershipId}")
            { Facts = [Number("attempts", x.Attempts), .. Times(("completed_at", x.CompletedAt))] });
    }

    // Set by name, so the database can sort the projection.
    private sealed class Receipt
    {
        public required string Source { get; init; }
        public required Guid Id { get; init; }
        public required Guid VesselId { get; init; }
        public required string Result { get; init; }
        public required DateTimeOffset ReceivedAt { get; init; }
        public required DateTimeOffset? CapturedAt { get; init; }
    }
    // The answers the server gave to the caller's own offline commands, from every source the caller may read now. Offline safety reports are
    // left out: their receipts belong to the confidential safety screens. A source without a capture time shows none.
    private async Task<CommandSectionDto> OfflineReceipts(CommandSectionDefinition d)
    {
        var me = actor.Id; var rows = new List<Receipt>(); var vessels = new HashSet<Guid>(); var total = 0;
        async Task Add(IQueryable<Receipt> own)
        {
            vessels.UnionWith(await own.Select(x => x.VesselId).Distinct().ToArrayAsync(ct)); total += await own.CountAsync(ct);
            rows.AddRange(await own.OrderByDescending(x => x.ReceivedAt).ThenBy(x => x.Id).Take(CommandDashboards.MaxRows).ToArrayAsync(ct));
        }
        if (SyncConflictCenterEndpoints.CrewReadable(actor))
            await Add(db.OfflineOutcomes.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId)).Select(x => new Receipt { Source = SyncConflictCenterEndpoints.CrewSource, Id = x.CommandId, VesselId = x.VesselId, Result = x.Result, ReceivedAt = x.ReceivedAt, CapturedAt = x.CapturedAt }));
        if (SyncConflictCenterEndpoints.TugReadable(actor))
        {
            await Add(db.TugOfflineOutcomes.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId)).Select(x => new Receipt { Source = SyncConflictCenterEndpoints.TugSource, Id = x.CommandId, VesselId = x.VesselId, Result = x.Result, ReceivedAt = x.ReceivedAt, CapturedAt = x.CapturedAt }));
            await Add(db.TugOperationOfflineOutcomes.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId)).Select(x => new Receipt { Source = SyncConflictCenterEndpoints.TugOperationsSource, Id = x.CommandId, VesselId = x.VesselId, Result = x.Result, ReceivedAt = x.ReceivedAt, CapturedAt = x.CapturedAt }));
        }
        var kinds = DailyOperationsPolicy.Kinds.Where(k => SyncConflictCenterEndpoints.DailyReadable(actor, k)).ToArray();
        if (kinds.Length > 0)
            await Add(db.DailyOfflineOutcomes.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId) && kinds.Contains(x.Kind)).Select(x => new Receipt { Source = SyncConflictCenterEndpoints.DailySource, Id = x.CommandId, VesselId = x.VesselId, Result = x.Result, ReceivedAt = x.ReceivedAt, CapturedAt = null }));
        if (SyncConflictCenterEndpoints.WorkOrderReadable(actor))
            await Add(db.WorkOrderOfflineOutcomes.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId)).Select(x => new Receipt { Source = SyncConflictCenterEndpoints.WorkOrderSource, Id = x.CommandId, VesselId = x.VesselId, Result = x.Result, ReceivedAt = x.ReceivedAt, CapturedAt = x.CapturedAt }));
        if (SyncConflictCenterEndpoints.CertificateRenewalReadable(actor))
            await Add(db.CertificateRenewalOfflineOutcomes.AsNoTracking().Where(x => x.ActorId == me && all.Contains(x.VesselId)).Select(x => new Receipt { Source = SyncConflictCenterEndpoints.CertificateRenewalSource, Id = x.CommandId, VesselId = x.VesselId, Result = x.Result, ReceivedAt = x.ReceivedAt, CapturedAt = x.CapturedAt }));
        if (total == 0) return Empty(d, CommandDashboards.NotCollected, "SOURCE_NOT_COLLECTED", all.Length);
        var page = rows.OrderByDescending(x => x.ReceivedAt).ThenBy(x => x.Id).Take(CommandDashboards.MaxRows).Select(x => new CommandRow(d.Key, "OfflineReceipt", x.Id, x.VesselId, Short(x.Id), x.Source,
            x.Result switch { "Committed" => "OFFLINE_COMMITTED", "MaterialConflict" => "MATERIAL_CONFLICT", "ServerRetained" => "SERVER_RETAINED", "CompletionRequested" => "COMPLETION_REQUESTED_PENDING_REVIEW", _ => "UNKNOWN" }, null, null, x.ReceivedAt, [], $"/app/offline-conflict-center?vessel={x.VesselId}")
            { Facts = Times(("captured_at", x.CapturedAt)) }).ToArray();
        Candidates.AddRange(page);
        // Own receipts of few vessels are the normal case, so vessels without one are not reported as a gap.
        return new(d.Key, d.Group, d.Kind, CommandDashboards.Available, null, vessels.Count, vessels.Count, total, false, page);
    }
}
