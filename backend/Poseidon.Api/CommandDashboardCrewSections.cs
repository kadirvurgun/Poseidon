using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SCREENS-REMAINING-A: crew records of one ship next to the MLC sources that this product does not hold. Rows carry the
// position and the dates only; a person is opened on the crew pages under their own identity policy.
internal sealed partial class CommandDashboardReader
{
    // Declared assignments that have not ended. A recorded contract end date is not a signed employment agreement.
    private Task<CommandSectionDto> CrewTerms(CommandSectionDefinition d)
    {
        var source = db.CrewAssignments.AsNoTracking().Where(a => all.Contains(a.VesselId));
        var rows = source.Where(a => a.To == null || a.To > today).OrderBy(a => a.ContractEndDate == null).ThenBy(a => a.ContractEndDate).ThenBy(a => a.Id)
            .Select(a => new { a.Id, a.VesselId, a.From, a.ContractEndDate,
                Position = db.CrewPositions.Where(p => p.VesselId == a.VesselId && p.Id == a.PositionId).Select(p => p.Code).FirstOrDefault() });
        return Rows(d, all, source.Select(a => a.VesselId), rows,
            a => new(d.Key, "CrewAssignment", a.Id, a.VesselId, Short(a.Id), a.Position, CommandDashboards.Declared, null, a.ContractEndDate, null,
                a.ContractEndDate == null ? [CommandDashboards.DateNotRecorded] : CommandDashboards.DueReasons(a.ContractEndDate, today), $"/app/crew-roster/{a.VesselId}")
            {
                Facts = a.From is { } from ? [new("assignment_start", Day(from)!)] : []
            });
    }

    // The state of the duty record only. Rest hours and their limits are calculated on the watchkeeping page.
    private Task<CommandSectionDto> RestRecords(CommandSectionDefinition d)
    {
        var source = db.CrewDutyLedgers.AsNoTracking().Where(l => all.Contains(l.VesselId));
        var rows = source.Where(l => l.State != CrewWorkRestPolicy.Withdrawn).OrderByDescending(l => l.CoverageEnd).ThenBy(l => l.Id).Select(l => new { l.Id, l.VesselId, l.CoverageStart, l.CoverageEnd, l.State });
        return Rows(d, all, source.Select(l => l.VesselId), rows,
            l => new(d.Key, "DutyLedger", l.Id, l.VesselId, Short(l.Id), null, l.State, null, null, l.CoverageEnd, [], $"/app/watchkeeping/{l.VesselId}")
            {
                Facts = [new("coverage_start", l.CoverageStart.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture))]
            });
    }
}
