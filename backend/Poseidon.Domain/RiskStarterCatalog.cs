namespace Poseidon.Domain;

// NP-09 starter risk matrices and hazard templates (Nozzle parity item 9). These are PROPOSALS shipped with the product, each with its source
// noted. They are never an approved production catalog (AGENTS.md, documents 49/50 rule) and never a default: RiskPolicy keeps "no default
// matrix, no universal threshold" (50.01 paragraph 37 / N06). A starter is only COPIED into a tenant DRAFT (a RiskMethod DRAFT or a risk
// template revision 1 DRAFT); the existing publication flow then needs a second person, so the copier never publishes the copy.
// Banding of the matrices (which cell is LOW/MEDIUM/HIGH/VERY_HIGH) is the proposal of this catalog; the company reviews and changes it.
public sealed record RiskStarter(string Code, string Kind, string Version, string Title, string WorkType, string[] SourceNotes, int Likelihoods, int Severities, int HazardCount);

public static class RiskStarterCatalog
{
    public const string Version = "NP-09-starter-v1", Method = "METHOD", Template = "TEMPLATE";
    public const string ProposalNote = "POSEIDON starter proposal NP-09 v1: not an approved catalog; the company reviews, changes and approves it";
    private const string Iso31010 = "ISO 31010:2019 Annex B (consequence/likelihood matrix technique; banding is company defined)";

    private static readonly (string Code, string Label)[] L5 = [("L1", "Rare"), ("L2", "Unlikely"), ("L3", "Possible"), ("L4", "Likely"), ("L5", "Almost certain")];
    private static readonly (string Code, string Label)[] S5 = [("S1", "Negligible"), ("S2", "Minor"), ("S3", "Moderate"), ("S4", "Major"), ("S5", "Catastrophic")];
    private static readonly (string Code, string Label)[] L4 = [("L1", "Unlikely"), ("L2", "Possible"), ("L3", "Likely"), ("L4", "Very likely")];
    private static readonly (string Code, string Label)[] S4 = [("S1", "Minor"), ("S2", "Moderate"), ("S3", "Major"), ("S4", "Severe")];
    private static readonly string[] Bands = ["LOW", "MEDIUM", "HIGH", "VERY_HIGH"];

    private sealed record HazardSeed(string Step, string Description, string[] Consequences, string[] Controls);
    private sealed record TemplateSeed(string Code, string Title, string WorkType, string[] VesselKinds, string[] Barriers, string[] Sources, HazardSeed[] Hazards);

    private static readonly TemplateSeed[] Templates =
    [
        new("RT-STARTER-HOT-WORK", "Hot work outside the workshop (starter proposal)", "HOT_WORK", [], ["Hot work permit", "Fire watch"],
            ["ISGOTT 6th edition, chapter 9 (hot work)", "SOLAS Chapter II-2 (fire protection)"],
            [new("Preparation", "Combustible material or vapour near the work area", ["Fire", "Explosion"], ["Remove or cover combustibles within the work area", "Gas test before and during the work"]),
             new("Work", "Sparks or heat reaching the far side of a bulkhead or deck", ["Fire in an adjacent space"], ["Inspect and guard the adjacent spaces", "Fire watch during and after the work"]),
             new("Work", "Fumes from welding or cutting", ["Respiratory harm"], ["Ventilation or extraction", "Respiratory protection where needed"])]),
        new("RT-STARTER-ENCLOSED", "Entry into an enclosed space (starter proposal)", "ENCLOSED_SPACE", [], ["Enclosed space entry permit", "Rescue arrangement"],
            ["IMO Resolution A.1050(27) Revised recommendations for entering enclosed spaces aboard ships", "SOLAS regulation XI-1/7 (atmosphere testing instrument)"],
            [new("Before entry", "Oxygen deficient, toxic or flammable atmosphere", ["Asphyxiation", "Poisoning", "Explosion"], ["Ventilate the space", "Test the atmosphere before entry and continuously"]),
             new("During entry", "Collapse of the entrant without help at hand", ["Fatality"], ["Attendant at the entrance with communication", "Rescue equipment and team ready"]),
             new("During entry", "Rescuer entering without protection", ["Multiple casualties"], ["Rescue drill and breathing apparatus for rescuers"])]),
        new("RT-STARTER-BUNKERING", "Bunkering (starter proposal)", "BUNKERING", ["SHIP", "TUG"], ["Bunker checklist", "Spill response readiness"],
            ["MARPOL Annex I regulation 12A and Annex VI (fuel oil)", "ISGOTT 6th edition ship/shore safety checklist (adapted)"],
            [new("Transfer", "Overflow of a tank", ["Oil spill", "Fire"], ["Agreed transfer rate and topping-off procedure", "Continuous tank level monitoring"]),
             new("Transfer", "Hose or connection failure", ["Oil spill"], ["Inspect hose and connections before transfer", "Emergency stop agreed and tested"])]),
        new("RT-STARTER-TOWAGE", "Towline connection and towing (starter proposal)", "TOWAGE", ["TUG"], ["Towage plan", "Snap-back zone marking"],
            ["OCIMF Mooring Equipment Guidelines (MEG4), snap-back zones", "IMO MSC.1/Circ.1175 Guidance on shipboard towing and mooring equipment"],
            [new("Connection", "Person inside a towline snap-back zone", ["Serious injury", "Fatality"], ["Mark snap-back zones and keep people clear", "Communication plan between tug and ship"]),
             new("Towing", "Girting or excessive towline load", ["Capsize of the tug", "Towline parting"], ["Quick release tested before the job", "Agreed towing limits and speed"])]),
    ];

    private static (string Code, string Label)[] Likelihoods(string code) => code == "RM-STARTER-5X5" ? L5 : L4;
    private static (string Code, string Label)[] Severities(string code) => code == "RM-STARTER-5X5" ? S5 : S4;
    // The proposed band of a cell: the product of the positions, cut at the quarter points of the largest product.
    public static int Band(int likelihood, int severity, int size)
    {
        var share = (double)(likelihood * severity) / (size * size);
        return share <= 0.16 ? 0 : share <= 0.36 ? 1 : share <= 0.64 ? 2 : 3;
    }

    public static readonly RiskStarter[] All =
    [
        new("RM-STARTER-5X5", Method, Version, "5x5 likelihood/severity matrix (starter proposal)", "", [ProposalNote, Iso31010], 5, 5, 0),
        new("RM-STARTER-4X4", Method, Version, "4x4 likelihood/severity matrix (starter proposal)", "", [ProposalNote, Iso31010], 4, 4, 0),
        .. Templates.Select(t => new RiskStarter(t.Code, Template, Version, t.Title, t.WorkType, [ProposalNote, .. t.Sources], 0, 0, t.Hazards.Length)),
    ];

    public static RiskStarter? Find(string? code) => All.FirstOrDefault(s => s.Code == code);

    // The method content of a matrix starter under the tenant code the copier chose.
    public static RiskMethodContent MethodContent(string starter, string code)
    {
        var l = Likelihoods(starter); var s = Severities(starter);
        var cells = l.SelectMany((x, i) => s.Select((y, j) => { var band = Band(i + 1, j + 1, l.Length); return new RiskMatrixCell(x.Code, y.Code, Bands[band], band); })).ToArray();
        return new(code, Find(starter)!.Title, [.. l.Select(x => new RiskMatrixCode(x.Code, x.Label))], [.. s.Select(x => new RiskMatrixCode(x.Code, x.Label))], cells,
            [ProposalNote, Iso31010], "Copied from the POSEIDON starter " + starter + " (" + Version + ") for company review");
    }

    // The template content of a hazard starter. ApprovalOwner stays empty, so the copy cannot be submitted before the company names its owner.
    public static RiskTemplateContent TemplateContent(string starter, Func<Guid> ids)
    {
        var t = Templates.Single(x => x.Code == starter);
        return new(t.Title, t.WorkType, t.VesselKinds, t.Barriers,
            [.. t.Hazards.Select(h => new RiskTemplateHazard(ids(), h.Step, h.Description, h.Consequences, [.. h.Controls.Select(c => new RiskTemplateControl(ids(), c, "PROPOSED", null, true, []))], []))],
            [ProposalNote, .. t.Sources], null, null);
    }
}
