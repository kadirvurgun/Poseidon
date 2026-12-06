using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// U-13 (UAT 05.12.2026): FICTIONAL vessel particulars for the synthetic test vessels, so applicability and the profile screens
// have different flag, type, GT (below/above 500 and 3000), trading area and cargo profiles to work with. Every value is an
// unverified synthetic declaration: provenance stays "Synthetic", the declaration and the source reference say FICTIONAL, the
// observation time stays Unknown, so the applicability context reads each field as Unverified and never as a verified fact.
// The IMO numbers are made up (1000xxx series, with a valid check digit) and belong to no ship.
// Only an untouched synthetic draft (revision 1, provenance Synthetic) gets a second revision; an operator edit is never changed.
public static class VesselProfileFixtures
{
    public const string Declaration = "KURGUSAL / FICTIONAL synthetic test profile. Unverified; not taken from any certificate, register or class record.";
    public const string SourceReference = "synthetic-demo/profile-v2 (KURGUSAL)";

    public sealed record Profile(string Imo, string Flag, string ShipType, string ClassSociety, string ClassNumber, string Gt, string Nt, string Dwt,
        string Loa, string Breadth, string Draft, string BuildDate, string MainPropulsionKw, string TradingArea, string CargoContext);

    private static readonly Guid DemoShip = Guid.Parse("30000000-0000-0000-0000-000000000001"), DemoTug = Guid.Parse("30000000-0000-0000-0000-000000000002"),
        DemoShipB = Guid.Parse("30000000-0000-0000-0000-000000000003"), DemoChem = Guid.Parse("30000000-0000-0000-0000-000000000004"),
        DemoBulk = Guid.Parse("30000000-0000-0000-0000-000000000005"), DemoRopax = Guid.Parse("30000000-0000-0000-0000-000000000006"),
        DemoTug2 = Guid.Parse("30000000-0000-0000-0000-000000000007");

    // GT spread: 290 and 450 (below 500), 2950 (between 500 and 3000), 4200, 8000, 12000 and 28500 (above 3000).
    public static IReadOnlyDictionary<Guid, Profile> Profiles { get; } = new Dictionary<Guid, Profile>
    {
        [DemoShip] = new("1000019", "Malta", "General cargo ship", "KURGUSAL Klas Kurulusu A", "FIC-GC-0001", "12000", "6400", "17500", "144.5", "23.0", "9.2",
            "2011-04-18", "6600", "International voyages (uluslararasi sefer)", "General cargo, packaged; no dangerous goods declared"),
        [DemoTug] = new("1000021", "Turkiye", "Harbour tug (ASD)", "KURGUSAL Klas Kurulusu B", "FIC-TUG-0001", "450", "135", "190", "28.0", "11.5", "5.1",
            "2016-09-02", "3700", "Port and approaches only, domestic (liman ici, yurt ici)", "No cargo carried; towage and escort service"),
        [DemoShipB] = new("1000033", "Liberia", "Bulk carrier", "KURGUSAL Klas Kurulusu A", "FIC-BC-0002", "8000", "4300", "12600", "120.0", "20.0", "8.4",
            "2008-02-11", "4400", "International voyages (uluslararasi sefer)", "Solid bulk cargo (grain)"),
        [DemoChem] = new("1000045", "Panama", "Chemical tanker (IBC Code type 2)", "KURGUSAL Klas Kurulusu C", "FIC-CT-0003", "4200", "1900", "6500", "105.0", "16.8", "6.9",
            "2014-06-30", "3200", "International voyages (uluslararasi sefer)", "Noxious liquid substances in bulk, MARPOL Annex II category Y"),
        [DemoBulk] = new("1000057", "Marshall Islands", "Bulk carrier", "KURGUSAL Klas Kurulusu A", "FIC-BC-0004", "28500", "16200", "50400", "189.9", "32.3", "12.0",
            "2019-11-05", "8200", "International voyages (uluslararasi sefer)", "Solid bulk cargo, IMSBC Code group C"),
        [DemoRopax] = new("1000069", "Turkiye", "Ro-ro passenger ship", "KURGUSAL Klas Kurulusu B", "FIC-RP-0005", "2950", "1100", "900", "88.0", "17.0", "3.9",
            "2003-05-21", "4000", "Domestic voyages only (yurt ici sefer)", "Passengers and road vehicles"),
        [DemoTug2] = new("1000071", "Turkiye", "Harbour tug (conventional twin screw)", "KURGUSAL Klas Kurulusu B", "FIC-TUG-0002", "290", "87", "120", "24.5", "9.8", "4.2",
            "1998-03-14", "2400", "Port only, domestic (liman ici)", "No cargo carried; towage service"),
    };

    public static RegulatoryDraftContent Content(Profile p) => new()
    {
        Imo = new("Known", p.Imo), Flag = new("Known", p.Flag), ShipType = new("Known", p.ShipType), ClassSociety = new("Known", p.ClassSociety), ClassNumber = new("Known", p.ClassNumber),
        Gt = new("Known", p.Gt), Nt = new("Known", p.Nt), Dwt = new("Known", p.Dwt), Loa = new("Known", p.Loa), Breadth = new("Known", p.Breadth), Draft = new("Known", p.Draft),
        BuildDate = new("Known", p.BuildDate), MainPropulsionKw = new("Known", p.MainPropulsionKw), TradingArea = new("Known", p.TradingArea), CargoContext = new("Known", p.CargoContext),
        // No contract date: a contract date without a pinned construction record stays Unknown (ApplicabilityContextResolver).
        Declaration = new("Known", Declaration), SourceReference = new("Known", SourceReference), SourceObservedAt = new("Unknown")
    };

    public static async Task<int> AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic profile fixtures require an administrative audited transaction.");
        var added = 0;
        foreach (var vessel in vessels)
        {
            if (!Profiles.TryGetValue(vessel.Id, out var profile)) continue;
            var draft = await db.RegulatoryDrafts.SingleOrDefaultAsync(x => x.TenantId == vessel.TenantId && x.VesselId == vessel.Id, ct);
            // Operator edits (any later revision) and other provenance are preserved.
            if (draft is not { Revision: 1, Provenance: "Synthetic" }) continue;
            var (content, errors) = RegulatoryDraftPolicy.Normalize(Content(profile));
            if (errors.Count > 0) throw new InvalidOperationException("Synthetic profile schema unavailable.");
            draft.ContentJson = RegulatoryDraftStorage.Serialize(content);
            draft.Revision = 2;
            draft.SavedAt = db.Clock.GetUtcNow();
            db.RegulatoryDraftRevisions.Add(draft.Snapshot());
            added++;
        }
        await db.SaveChangesAsync(ct);
        // Caller commits.
        return added;
    }
}
