using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

// UAT5-SCREENS-20261207 (PO 021 "Kullanıcılar"): the person behind an account, so administration lists show a name instead of
// an account id. Which person an account belongs to is personnel data (hr.employment.read and crew.read, the rule of the tug and
// crew directories); the name itself follows the crew identity policy (HrEndpoints.Label). No name is ever derived from the
// account, the IdP subject or an e-mail address.
// NameState: Visible (DisplayName set), NotRecorded (linked person without a name), Restricted (the caller may not see who it is),
// Unavailable (identity storage unreadable, ambiguous link or not resolved in this response) or NotLinked (no active person link).
public sealed record AccountPersonLabelDto(Guid AccountId, string? DisplayName, string NameState);

internal static class AccountPersonLabels
{
    internal const string Restricted = "Restricted", NotLinked = "NotLinked", Unavailable = "Unavailable", Visible = "Visible";
    internal static readonly string[] States = [Visible, "NotRecorded", Restricted, Unavailable, NotLinked];

    internal static bool MayLink(TrustedActor actor) =>
        actor.CanRead && actor.Permissions.Contains("hr.employment.read") && actor.Permissions.Contains("crew.read");

    /// <summary>One label per requested account (tenant query filters apply to links and people).</summary>
    internal static async Task<Dictionary<Guid, AccountPersonLabelDto>> ResolveAsync(HttpContext h, PoseidonDbContext db, TrustedActor actor,
        IEnumerable<Guid> accounts, CancellationToken ct)
    {
        var ids = accounts.Where(x => x != Guid.Empty).Distinct().ToArray();
        if (ids.Length == 0) return [];
        if (!MayLink(actor)) return ids.ToDictionary(x => x, x => new AccountPersonLabelDto(x, null, Restricted));
        var links = (await db.HrPersonAccounts.AsNoTracking().Where(l => l.State == "Active" && ids.Contains(l.AccountId))
            .Select(l => new { l.AccountId, l.PersonId }).ToArrayAsync(ct)).GroupBy(l => l.AccountId)
            .ToDictionary(g => g.Key, g => g.Select(l => l.PersonId).Distinct().ToArray());
        var people = links.Values.Where(x => x.Length == 1).Select(x => x[0]).Distinct().ToArray();
        var names = people.Length == 0 ? [] : (await db.Persons.AsNoTracking().Where(p => people.Contains(p.Id)).ToArrayAsync(ct))
            .ToDictionary(p => p.Id, p => HrEndpoints.Label(h, actor, p));
        return ids.ToDictionary(x => x, x =>
        {
            if (!links.TryGetValue(x, out var linked)) return new AccountPersonLabelDto(x, null, NotLinked);
            // Two people behind one account is a data defect: no name is chosen.
            if (linked.Length != 1 || !names.TryGetValue(linked[0], out var label)) return new AccountPersonLabelDto(x, null, Unavailable);
            return label.NameState == Visible && label.DisplayName != null ? new AccountPersonLabelDto(x, label.DisplayName, Visible)
                : new AccountPersonLabelDto(x, null, label.NameState == Visible ? "NotRecorded" : label.NameState);
        });
    }
}
