using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// Opt-in example company rules for a test environment, loaded with the demo fixtures. Per tenant one FICTIONAL complete DRAFT of every kind that has
// no rule yet. No approval is seeded: a person approves the draft on the rules tab, and only then the step it belongs to opens. Add-missing; edits kept.
public static class CompanyRuleFixtures
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal static JsonSerializerOptions JsonOptions => Json;
    internal static string SyntheticHash(Guid tenant, string kind, string json) => RegisterStorage.Hash("SyntheticUnverified:" + tenant + ":" + kind + ":" + json);
    private const string Basis = "FICTIONAL example for testing. Not a company procedure, not an expert opinion and not a legal text.";
    public static Guid RuleId(Guid tenant, string kind) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.company-rule.v1:" + tenant.ToString("D") + ":" + kind)).AsSpan(0, 16));
    private static RuleItem Check(string key, string text, string? area, bool notApplicable) => new(key, text, area, true, notApplicable);

    public static CompanyRuleContent Example(string kind) => kind switch
    {
        CompanyRulePolicy.MocImpact => CompanyRuleContent.Empty with { Title = "FICTIONAL impact questions", Basis = Basis, Items =
            [.. CompanyRulePolicy.MocAreas.Select(a => new RuleItem(a, "Does the change affect this area: " + a.ToLowerInvariant() + "?", a, true, null))] },
        CompanyRulePolicy.Arrival => CompanyRuleContent.Empty with { Title = "FICTIONAL arrival checklist", Basis = Basis, ValidityMinutes = 240, AcceptableAreas = ["crew", "technical", "statutory", "cargo", "weather"], Items =
        [
            Check("DRILLS", "Safety equipment and drills are in order for the arrival", "safety", false), Check("MUSTER", "Emergency duties are assigned for the arrival", "emergency", false),
            Check("WATCH", "The watch and rest plan for the arrival is set", "duty", false), Check("PORT-INFO", "Port information and the berth are confirmed", "port", false),
            Check("PILOT", "Pilot boarding time and place are confirmed", "pilotage", true), Check("CARGO", "Cargo papers for the port are ready", "cargo", true), Check("WEATHER", "Weather at the port is within the limits of the ship", "weather", false),
            Check("CERTIFICATES", "The certificate list of the ship was checked against the originals", "statutory", false)
        ] },
        CompanyRulePolicy.VoyageClosure => CompanyRuleContent.Empty with { Title = "FICTIONAL voyage closing list", Basis = Basis, RequireDeparture = true, Items =
            [Check("LOGBOOK", "The log book entries of the voyage are complete", null, false), Check("PORT-PAPERS", "The port papers are filed", null, true), Check("OPEN-POINTS", "Open points were handed over", null, false)] },
        CompanyRulePolicy.Review => CompanyRuleContent.Empty with { Title = "FICTIONAL review rule", Basis = Basis, MinimumPresent = 2, Items =
            [new("SAFETY", "Safety performance", null, null, null), new("AUDITS", "Results of audits and inspections", null, null, null)] },
        CompanyRulePolicy.Mandate => CompanyRuleContent.Empty with { Title = "FICTIONAL approval rule", Basis = Basis, Mandates = [new(CompanyRulePolicy.PermissionHolder, null, CompanyRulePolicy.Approvals)] },
        CompanyRulePolicy.Cargo => CompanyRuleContent.Empty with { Title = "FICTIONAL cargo rule set", Basis = Basis, ValidityMinutes = 43200, AcceptableAreas = ["PACKAGED", "SOLID_BULK"], RequiredInputs = ["DECLARATION", "CLASSIFICATION"],
            Mandates = [new(CompanyRulePolicy.PermissionHolder, null, CompanyRulePolicy.CargoApprovals)], Items =
        [
            Check("CLASS-PAPER", "The classification paper was compared with the publication on board", CompanyRulePolicy.CargoClassification, false), Check("SEGREGATION", "The stowage was compared with the segregation table in the publication on board", "SEGREGATION", true),
            Check("MARKS", "Marks, labels and placards agree with the declaration", "MARKING", true), Check("COMPATIBLE", "The cargo is compatible with the cargo next to it", "COMPATIBILITY", true),
            Check("PAPERS", "All papers of the file were seen", "EVIDENCE_COMPLETENESS", false), Check("CREW", "The crew on duty knows the procedure for this cargo", "CREW_COMPETENCE", false), Check("EQUIPMENT", "The protective and fire equipment for this cargo is in place", "EQUIPMENT", false),
            Check("BULK-STATE", "The condition of the bulk cargo agrees with the laboratory paper", "BULK_CONDITION", true), Check("GRAIN", "The grain plan of the ship is in order", "GRAIN_PLAN", true)
        ] },
        CompanyRulePolicy.Culture => CompanyRuleContent.Empty with { Title = "FICTIONAL safety culture method", Basis = Basis, MinimumPresent = SafetyCulturePolicy.MinimumGroup, PeriodMonths = 1, AcceptableAreas = ["OBSERVATION", "NEAR_MISS"], Items =
        [
            new("REPORTS", "Submitted ordinary observations and near misses with a named writer", SafetyCulturePolicy.Submissions, null, null), new("CARDS", "Learning cards published in the period and not withdrawn", SafetyCulturePolicy.Published, null, null),
            new("FOLLOW-UP", "Learning cards with a check due in the period whose effect another person verified", SafetyCulturePolicy.FollowUp, null, null)
        ] },
        CompanyRulePolicy.Value => CompanyRuleContent.Empty with { Title = "FICTIONAL value method", Basis = Basis, MinimumPresent = 5, PeriodMonths = 1, Items =
        [
            new("TASKS", "Finished departure checks of all started departure checks", CustomerValuePolicy.TaskSuccess, null, null), new("SEARCH", "Seconds from the request for a certificate until it is open", CustomerValuePolicy.SearchTime, null, null),
            new("TWICE", "How often the same value was entered again in ten departure checks", CustomerValuePolicy.DuplicateEntry, null, null)
        ] },
        // The example allows only the test service, which sends nothing to an AI. Allowing the real one is a decision of the company.
        CompanyRulePolicy.Copilot => CompanyRuleContent.Empty with { Title = "FICTIONAL assistant rule", Basis = Basis, AcceptableAreas = [CopilotPolicy.Documents, CopilotPolicy.Certificates, CopilotPolicy.Maintenance, CopilotPolicy.Voyages], RequiredInputs = [CopilotPolicy.TestExtract] },
        CompanyRulePolicy.Reporting => CompanyRuleContent.Empty with { Title = "FICTIONAL rule for confidential reports", Basis = Basis, Items =
        [
            new("NOTICE-1", "FICTIONAL notice: your name is kept apart from the report", CompanyRulePolicy.PrivacyNotice, null, null), new("NOTICE-2", "FICTIONAL notice: every reading of your name needs a purpose and is recorded", CompanyRulePolicy.PrivacyNotice, null, null),
            new("STEP-1", "FICTIONAL step: write what happened without names", CompanyRulePolicy.ReportingProcedure, null, null), new("STEP-2", "FICTIONAL step: keep the follow-up code to read the answer", CompanyRulePolicy.ReportingProcedure, null, null)
        ] },
        CompanyRulePolicy.Independence => CompanyRuleContent.Empty with { Title = "FICTIONAL independence rule", Basis = Basis, ChairMayApproveMinutes = false, ParticipantMayDecide = false, VerifierMayEvaluate = true },
        CompanyRulePolicy.TugClosure => CompanyRuleContent.Empty with { Title = "FICTIONAL tug job closing list", Basis = Basis, Items =
            [Check("TIMES", "Start and end times were compared with the logs of the tugs", null, false), Check("EVIDENCE", "Photos and papers of the job are filed", null, true), Check("OPEN-POINTS", "Defects and open points were handed over", null, false)] },
        CompanyRulePolicy.Ports => CompanyRuleContent.Empty with { Title = "FICTIONAL port list", Basis = Basis, Items =
            [new("FIC-NORTH", "FICTIONAL North Harbour", null, null, null), new("FIC-SOUTH", "FICTIONAL South Harbour", null, null, null)] },
        CompanyRulePolicy.Suppliers => CompanyRuleContent.Empty with { Title = "FICTIONAL supplier list", Basis = Basis, Items =
            [new("FIC-BUNKER", "FICTIONAL Bunker Supply", null, null, null), new("FIC-SPARES", "FICTIONAL Spare Parts Trading", null, null, null)] },
        CompanyRulePolicy.CyberSeverity => CompanyRuleContent.Empty with { Title = "FICTIONAL severity scale for cyber cases", Basis = Basis, Items =
        [
            new("LOW", "FICTIONAL: one office system is disturbed and work goes on", "LOW", null, null), new("MEDIUM", "FICTIONAL: several office systems are disturbed", "MEDIUM", null, null),
            new("HIGH", "FICTIONAL: a system on board is disturbed and a replacement is in use", "HIGH", null, null), new("CRITICAL", "FICTIONAL: a system on board is lost and there is no replacement", "CRITICAL", null, null)
        ] },
        CompanyRulePolicy.CyberResponse => CompanyRuleContent.Empty with { Title = "FICTIONAL response method for cyber cases", Basis = Basis, ValidityMinutes = 1440,
            Mandates = [new(CompanyRulePolicy.PermissionHolder, null, CompanyRulePolicy.ResponseApprovals)], Items =
        [
            Check("LIMITED", "The measure reaches only the named system", CompanyRulePolicy.Containment, false), Check("UNDO", "It is known how the measure is taken back", CompanyRulePolicy.Containment, false),
            Check("SAFE-STATE", "The ship is in a state in which this system may be taken out of use", CompanyRulePolicy.OtAuthorisation, false), Check("REPLACEMENT", "A replacement or a manual procedure is ready", CompanyRulePolicy.OtAuthorisation, true),
            Check("NO-SPREAD", "Another person looked at the systems next to it and saw no effect", CompanyRulePolicy.NoContainment, false), Check("NO-SAFETY-EFFECT", "The effect on safety was looked at by a person who did not write the case", CompanyRulePolicy.NoContainment, false)
        ] },
        CompanyRulePolicy.CyberClosure => CompanyRuleContent.Empty with { Title = "FICTIONAL rule for closing a cyber case", Basis = Basis, ValidityMinutes = 60,
            Mandates = [new(CompanyRulePolicy.PermissionHolder, null, CompanyRulePolicy.ClosureApprovals)], Items =
        [
            Check("IMPACT", "The effects of the case are written down", "IMPACT", false), Check("RESTORED", "The system works again and a person checked it", "RESTORATION", false), Check("MONITORED", "The system was watched for the whole time and nothing was seen", "MONITORING", false),
            Check("PERSONAL-DATA", "It is decided whether personal data was concerned and who was told", "PERSONAL_DATA", false), Check("KEEP", "It is decided how long the records of the case are kept", "RETENTION", false)
        ] },
        CompanyRulePolicy.CyberControls => CompanyRuleContent.Empty with { Title = "FICTIONAL required controls", Basis = Basis, PeriodMonths = 12, RecoveryMinutes = 480, DataLossMinutes = 1440, AcceptableAreas = ["HIGH", "CRITICAL"], Items =
            [new("FIC-BACKUP", "FICTIONAL backup control", CompanyRulePolicy.ControlArea, null, null), new("FIC-ACCESS", "FICTIONAL check of the accounts", CompanyRulePolicy.AccessReview, null, null)] },
        CompanyRulePolicy.CrewHandover => CompanyRuleContent.Empty with { Title = "FICTIONAL handover rule for crew changes", Basis = Basis, ValidityMinutes = 20160, AcceptableAreas = CompanyRulePolicy.CrewSources, Items =
            [Check("HANDOVER-TIME", "Time for a handover on board is planned", null, true), Check("HANDOVER-NOTES", "The person who leaves writes handover notes", null, true), Check("TOLD", "The Master was told about the change", null, false)] },
        CompanyRulePolicy.Certificates => CompanyRuleContent.Empty with { Title = "FICTIONAL list of required certificates", Basis = Basis, Items =
            [new("FIC-SAFETY", "FICTIONAL safety certificate", CompanyRulePolicy.AllVessels, null, null), new("FIC-TOWING", "FICTIONAL towing certificate", CompanyRulePolicy.Tugs, null, null)] },
        CompanyRulePolicy.Evidence => CompanyRuleContent.Empty with { Title = "FICTIONAL list of required evidence", Basis = Basis, Items =
            [new("FIC-DRILL", "FICTIONAL drill record", null, null, null, "FICTIONAL drill control"), new("FIC-INSPECTION", "FICTIONAL inspection report", null, null, null, "FICTIONAL inspection control")] },
        CompanyRulePolicy.Drills => CompanyRuleContent.Empty with { Title = "FICTIONAL drill intervals", Basis = Basis, Items =
            [new("FIRE", "FICTIONAL fire drill", "FIRE", null, null, IntervalDays: 30), new("ABANDON", "FICTIONAL abandon ship drill", "ABANDON_SHIP", null, null, IntervalDays: 30), new("POLLUTION", "FICTIONAL pollution drill", "POLLUTION", null, null, IntervalDays: 180)] },
        CompanyRulePolicy.RecordCodes => CompanyRuleContent.Empty with { Title = "FICTIONAL record book codes", Basis = Basis, Items =
            [new("FIC-OIL-1", "FICTIONAL transfer of oil residue", ShipRecordPolicy.OilOne, null, null), new("FIC-GARBAGE-1", "FICTIONAL garbage given ashore", ShipRecordPolicy.Garbage, null, null), new("FIC-BALLAST-1", "FICTIONAL ballast uptake", ShipRecordPolicy.Ballast, null, null)] },
        // A draft only: the method stays unapproved until another person approves it, so no seeded load line check reads READY.
        CompanyRulePolicy.LoadLineMethods => CompanyRuleContent.Empty with { Title = "FICTIONAL load line comparison methods", Basis = Basis, Items =
            [new("FIC-DIRECT-DRAFT", "FICTIONAL direct reading of each draft against the draft of the recorded mark", null, null, null)] },
        // PTW lists and thresholds stay drafts: no permit gate opens until a person approves the company's own values.
        CompanyRulePolicy.PtwWorkTypes => CompanyRuleContent.Empty with { Title = "FICTIONAL permit work types", Basis = Basis, Items =
            [new("HOT_WORK", "FICTIONAL hot work", null, null, null), new("ENCLOSED_SPACE", "FICTIONAL enclosed space entry", null, null, null), new("WORK_AT_HEIGHT", "FICTIONAL work at height", null, null, null),
             new("ELECTRICAL", "FICTIONAL electrical work", null, null, null), new("LIFTING", "FICTIONAL lifting operation", null, null, null)] },
        // FICTIONAL numbers for testing the screens only; they are not expert thresholds and no product default.
        CompanyRulePolicy.PtwGasLimits => CompanyRuleContent.Empty with { Title = "FICTIONAL gas limits for testing", Basis = Basis, Items =
            [new("O2-MIN", "19.5", PermitToWorkPolicy.O2Min, null, null), new("O2-MAX", "23.5", PermitToWorkPolicy.O2Max, null, null), new("LEL-MAX", "1", PermitToWorkPolicy.LelMax, null, null),
             new("H2S-MAX", "1", PermitToWorkPolicy.H2sMax, null, null), new("CO-MAX", "25", PermitToWorkPolicy.CoMax, null, null), new("RETEST", "120", PermitToWorkPolicy.RetestMinutes, null, null)] },
        // Drafts only: no idea can be evaluated and no review date exists until another person approves them.
        CompanyRulePolicy.IdeaMethod => CompanyRuleContent.Empty with { Title = "FICTIONAL idea evaluation criteria", Basis = Basis, AcceptableAreas = [IdeaPolicy.Anonymous], Items =
            [new("SAFETY", "FICTIONAL effect on safety", null, null, null), new("EFFORT", "FICTIONAL effort to carry it out", null, null, null), new("REACH", "FICTIONAL number of vessels it helps", null, null, null)] },
        CompanyRulePolicy.RiskReview => CompanyRuleContent.Empty with { Title = "FICTIONAL risk review intervals", Basis = Basis, Items =
            [new("HOT", "FICTIONAL hot work review", "HOT_WORK", null, null, IntervalDays: 180), new("ENCLOSED", "FICTIONAL enclosed space review", "ENCLOSED_SPACE", null, null, IntervalDays: 180),
             new("MAINT", "FICTIONAL maintenance review", "MAINTENANCE", null, null, IntervalDays: 365)] },
        // QA RAD-005 m1/m2: a draft with no age limit and no allowed case. No day count is invented; the company enters its own and another person approves it.
        CompanyRulePolicy.CyberInventory => CompanyRuleContent.Empty with { Title = "FICTIONAL cyber inventory rule", Basis = Basis },
        // NP-02: FICTIONAL numbers for testing the screens only. The draft counts for nothing until another person approves the company's own limits.
        CompanyRulePolicy.TugWeather => CompanyRuleContent.Empty with { Title = "FICTIONAL towage weather limits for testing", Basis = Basis, ValidityMinutes = 720, Items =
            [new("WIND", "25", TugWeatherPolicy.Area("Harbour Towage", TugWeatherPolicy.Wind), null, null), new("GUST", "35", TugWeatherPolicy.Area("Harbour Towage", TugWeatherPolicy.Gust), null, null),
             new("WAVE", "1.5", TugWeatherPolicy.Area("Harbour Towage", TugWeatherPolicy.Wave), null, null), new("VISIBILITY", "1", TugWeatherPolicy.Area("Harbour Towage", TugWeatherPolicy.Visibility), null, null),
             new("CURRENT", "2", TugWeatherPolicy.Area("Harbour Towage", TugWeatherPolicy.Current), null, null),
             new("OBSERVATION_AGE", "60", TugWeatherPolicy.ObservationAge, null, null), new("BEFORE_START", "120", TugWeatherPolicy.StartWithin, null, null)] },
        // The hours of rest are the limits of MLC A2.3 and STCW A-VIII/1; the age of the record, the shortest period, the counting method and its reference are FICTIONAL choices. The draft judges nobody until another person approves it.
        CompanyRulePolicy.CrewRest => CompanyRuleContent.Empty with { Title = "FICTIONAL hours of rest rule for testing", Basis = Basis, Items =
            [new("REST_24H", "10", CrewRestRulePolicy.Day, null, null), new("REST_7D", "77", CrewRestRulePolicy.Week, null, null), new("PARTS", "2", CrewRestRulePolicy.Parts, null, null),
             new("LONGEST", "6", CrewRestRulePolicy.Longest, null, null), new("GAP", "14", CrewRestRulePolicy.Gap, null, null), new("RECORD_AGE", "12", CrewRestRulePolicy.RecordAge, null, null), new("SHORTEST", "1", CrewRestRulePolicy.Shortest, null, null),
             new("COUNT_METHOD", CrewRestRulePolicy.FromDuty, CrewRestRulePolicy.CountMethod, null, null), new("COUNT_REFERENCE", "FICTIONAL guidance of the flag state, for testing only", CrewRestRulePolicy.CountReference, null, null)] },
        CompanyRulePolicy.SmsReview => CompanyRuleContent.Empty with { Title = "FICTIONAL interval of the Master's review", Basis = Basis, Items = [new("REVIEW", "FICTIONAL review of the safety management system", null, null, null, IntervalDays: 365)] },
        // NP-10: how many failed scheduled runs in a row pause a report schedule (the product default is 5 without an approved rule).
        CompanyRulePolicy.ReportSchedule => CompanyRuleContent.Empty with { Title = "FICTIONAL pause rule of report schedules for testing", Basis = Basis, MinimumPresent = 5 },
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic rule fixtures require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var tenant in tenants) foreach (var kind in CompanyRulePolicy.Kinds)
        {
            // A rule of the company itself, also an old one, always wins over an example.
            if (await db.CompanyRules.AnyAsync(r => r.TenantId == tenant.Id && r.Kind == kind, ct)) continue;
            var content = Example(kind); if (!CompanyRulePolicy.ValidDraft(kind, content)) throw new InvalidOperationException("Synthetic rule schema unavailable.");
            var json = JsonSerializer.Serialize(content, Json);
            db.CompanyRules.Add(new() { TenantId = tenant.Id, Id = RuleId(tenant.Id, kind), Kind = kind, ContentJson = json, Hash = SyntheticHash(tenant.Id, kind, json), SavedAt = now, Provenance = "SyntheticUnverified" });
        }
        await db.SaveChangesAsync(ct);
        // Caller commits.
    }
}
