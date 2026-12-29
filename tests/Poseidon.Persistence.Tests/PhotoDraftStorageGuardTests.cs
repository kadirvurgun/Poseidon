using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// RAD-007 (QA S2 #2): a photo draft (S1 meter reading, S2 defect) moves PENDING -> one answer -> one decision, or PENDING -> a decision.
// Every refusal comes from the audited SaveChanges guard before any database access; an allowed step only fails later at the unreachable database.
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-007")]
public sealed class PhotoDraftStorageGuardTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private const string Guard = "is answered once and decided once";
    private static PoseidonDbContext Context() => new(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    private static PhotoDefectDraft Defect(string state) => new()
    {
        TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), FileId = Guid.NewGuid(), FileRevision = 1, FileChecksum = new string('A', 64), State = state,
        ObservationStatus = state switch { "SUGGESTED" => "OBSERVED", "NOTHING_FOUND" => "NOTHING_VISIBLE", "UNREADABLE" => "UNREADABLE", _ => null },
        SuggestedKind = state == "SUGGESTED" ? "LEAK" : null, SuggestedText = state == "SUGGESTED" ? "FICTIONAL leak" : null,
        FailureCode = state == "FAILED" ? "vision_output_invalid" : null, RequestedBy = Guid.NewGuid(), RequestedAt = DateTimeOffset.UtcNow, Revision = state == "PENDING" ? 1 : 2,
    };
    private static PhotoReadingDraft Reading(string state) => new()
    {
        TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), PointId = Guid.NewGuid(), FileId = Guid.NewGuid(), FileRevision = 1, FileChecksum = new string('A', 64),
        State = state, ReadStatus = state == "SUGGESTED" ? "READ" : null, SuggestedValue = state == "SUGGESTED" ? "12.5" : null, RequestedBy = Guid.NewGuid(),
        RequestedAt = DateTimeOffset.UtcNow, Revision = state == "PENDING" ? 1 : 2,
    };

    private static void Refused<T>(T draft, Action<T> change) where T : class
    {
        using var db = Context(); db.Attach(draft); change(draft);
        Assert.Contains(Guard, Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
    }
    // Allowed by the guard: whatever fails afterwards is the unreachable database, never the guard.
    private static void Allowed<T>(T draft, Action<T> change) where T : class
    {
        using var db = Context(); db.Attach(draft); change(draft);
        var error = Record.Exception(() => db.SaveChanges());
        Assert.False(error is InvalidOperationException && error.Message.Contains(Guard, StringComparison.Ordinal), error?.Message);
    }
    private static void Decide(PhotoDefectDraft d, string state) { d.State = state; d.DecidedBy = Guid.NewGuid(); d.DecidedAt = DateTimeOffset.UtcNow; d.DecisionReason = "FICTIONAL"; d.Revision++; if (state == "CONFIRMED") d.DefectId = Guid.NewGuid(); }
    private static void Decide(PhotoReadingDraft d, string state) { d.State = state; d.DecidedBy = Guid.NewGuid(); d.DecidedAt = DateTimeOffset.UtcNow; d.DecisionReason = "FICTIONAL"; d.Revision++; if (state == "CONFIRMED") d.ReadingId = Guid.NewGuid(); }

    [Fact]
    public void A_pending_defect_draft_takes_one_answer_or_one_decision()
    {
        Allowed(Defect("PENDING"), d => { d.State = "SUGGESTED"; d.ObservationStatus = "OBSERVED"; d.SuggestedKind = "LEAK"; d.SuggestedText = "FICTIONAL"; d.AnsweredAt = DateTimeOffset.UtcNow; d.Revision++; });
        Allowed(Defect("PENDING"), d => Decide(d, "REJECTED"));
        // An answer never carries a decision in the same step, PENDING never stays PENDING with a new revision, and the revision moves by exactly one.
        Refused(Defect("PENDING"), d => { d.State = "SUGGESTED"; d.DecidedBy = Guid.NewGuid(); d.Revision++; });
        Refused(Defect("PENDING"), d => d.Revision++);
        Refused(Defect("PENDING"), d => { d.State = "FAILED"; d.FailureCode = "vision_output_invalid"; d.Revision += 2; });
        // The photo pin and the request never move.
        Refused(Defect("PENDING"), d => { d.State = "FAILED"; d.FailureCode = "x"; d.FileChecksum = new string('B', 64); d.Revision++; });
    }

    [Fact]
    public void An_answered_defect_draft_takes_only_a_decision_and_keeps_its_answer()
    {
        foreach (var from in new[] { "SUGGESTED", "NOTHING_FOUND", "UNREADABLE", "FAILED" })
        {
            Allowed(Defect(from), d => Decide(d, "CONFIRMED"));
            Allowed(Defect(from), d => Decide(d, "REJECTED"));
            Refused(Defect(from), d => { d.State = "PENDING"; d.Revision++; });
            Refused(Defect(from), d => { d.State = "SUGGESTED"; d.SuggestedText = "FICTIONAL rewritten"; d.SuggestedKind = "CRACK"; d.ObservationStatus = "OBSERVED"; d.Revision++; });
            Refused(Defect(from), d => { Decide(d, "CONFIRMED"); d.SuggestedText = "FICTIONAL rewritten"; });
        }
    }

    [Fact]
    public void A_decided_defect_draft_is_final_and_never_deleted()
    {
        foreach (var from in new[] { "CONFIRMED", "REJECTED" })
        {
            Refused(Defect(from), d => { d.State = "SUGGESTED"; d.Revision++; });
            Refused(Defect(from), d => { d.DecisionReason = "FICTIONAL changed"; d.Revision++; });
        }
        using var db = Context(); db.Entry(Defect("SUGGESTED")).State = EntityState.Deleted;
        Assert.Contains(Guard, Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_meter_reading_draft_follows_the_same_steps()
    {
        Allowed(Reading("PENDING"), d => { d.State = "SUGGESTED"; d.ReadStatus = "READ"; d.SuggestedValue = "1"; d.AnsweredAt = DateTimeOffset.UtcNow; d.Revision++; });
        Allowed(Reading("PENDING"), d => Decide(d, "REJECTED"));
        Allowed(Reading("FAILED"), d => Decide(d, "CONFIRMED"));
        Refused(Reading("SUGGESTED"), d => { d.SuggestedValue = "99"; d.Revision++; });
        Refused(Reading("SUGGESTED"), d => { d.State = "PENDING"; d.Revision++; });
        Refused(Reading("CONFIRMED"), d => { d.State = "REJECTED"; d.Revision++; });
        Refused(Reading("PENDING"), d => d.Revision++);
        using var db = Context(); db.Entry(Reading("PENDING")).State = EntityState.Deleted;
        Assert.Contains(Guard, Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
    }
    // RAD-007-S3: a nameplate draft follows the same steps; a confirmation names the equipment, its revision and the fields the person typed.
    private static PhotoNameplateDraft Nameplate(string state) => new()
    {
        TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), FileId = Guid.NewGuid(), FileRevision = 1, FileChecksum = new string('A', 64), State = state,
        ReadStatus = state switch { "SUGGESTED" => "READ", "NOT_FOUND" => "NOT_PRESENT", "UNREADABLE" => "UNREADABLE", _ => null },
        SuggestedSerial = state == "SUGGESTED" ? "FICTIONAL-1" : null, FailureCode = state == "FAILED" ? "vision_output_invalid" : null,
        RequestedBy = Guid.NewGuid(), RequestedAt = DateTimeOffset.UtcNow, Revision = state == "PENDING" ? 1 : 2,
    };
    private static void Decide(PhotoNameplateDraft d, string state)
    {
        d.State = state; d.DecidedBy = Guid.NewGuid(); d.DecidedAt = DateTimeOffset.UtcNow; d.DecisionReason = "FICTIONAL"; d.Revision++;
        if (state == "CONFIRMED") { d.AssetId = Guid.NewGuid(); d.AssetRevision = 2; d.AppliedFields = "SERIAL"; }
    }

    [Fact]
    public void A_nameplate_draft_is_answered_once_decided_once_and_keeps_its_reading()
    {
        Allowed(Nameplate("PENDING"), d => { d.State = "SUGGESTED"; d.ReadStatus = "READ"; d.SuggestedModel = "FICTIONAL"; d.AnsweredAt = DateTimeOffset.UtcNow; d.Revision++; });
        Allowed(Nameplate("PENDING"), d => Decide(d, "REJECTED"));
        foreach (var from in new[] { "SUGGESTED", "NOT_FOUND", "UNREADABLE", "FAILED" })
        {
            Allowed(Nameplate(from), d => Decide(d, "CONFIRMED"));
            Allowed(Nameplate(from), d => Decide(d, "REJECTED"));
            Refused(Nameplate(from), d => { d.SuggestedSerial = "FICTIONAL-2"; d.ReadStatus = "READ"; d.State = "SUGGESTED"; d.Revision++; });
            Refused(Nameplate(from), d => { Decide(d, "CONFIRMED"); d.SuggestedMaker = "FICTIONAL rewritten"; });
        }
        // An answer never names equipment in the same step; the photo pin never moves; a decision is final.
        Refused(Nameplate("PENDING"), d => { d.State = "SUGGESTED"; d.ReadStatus = "READ"; d.SuggestedModel = "X"; d.AssetId = Guid.NewGuid(); d.Revision++; });
        Refused(Nameplate("PENDING"), d => { d.State = "FAILED"; d.FailureCode = "x"; d.FileRevision = 2; d.Revision++; });
        Refused(Nameplate("CONFIRMED"), d => { d.AppliedFields = "MAKER"; d.Revision++; });
        Refused(Nameplate("REJECTED"), d => { d.State = "CONFIRMED"; d.Revision++; });
        using var db = Context(); db.Entry(Nameplate("SUGGESTED")).State = EntityState.Deleted;
        Assert.Contains(Guard, Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
    }
}
