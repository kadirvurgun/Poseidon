using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// NP-06 / NP-09. Every refusal comes before any database access. FICTIONAL rows only.
[Trait("Category", "Unit")]
public sealed class CrewSelfServiceStorageGuardTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static CrewCredentialDraft Draft(string state = "DRAFT") => new() { TenantId = Tenant, Id = Guid.NewGuid(), PersonId = Guid.NewGuid(), AccountId = Guid.NewGuid(), CertificateType = "FICTIONAL", State = state };
    private static CrewCorrectionRequest Request(string state = "OPEN") => new() { TenantId = Tenant, Id = Guid.NewGuid(), PersonId = Guid.NewGuid(), AccountId = Guid.NewGuid(), Field = "EMAIL", Requested = "FICTIONAL", State = state };
    private static void Refused(Action<PoseidonDbContext> arrange, string text)
    {
        using var db = new PoseidonDbContext(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request")); arrange(db);
        Assert.Contains(text, Assert.IsType<InvalidOperationException>(Record.Exception(() => db.SaveChanges())).Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "NP-06")]
    public void A_draft_is_decided_once_and_its_declaration_never_changes()
    {
        Refused(db => db.Add(Draft("VERIFIED")), "certificate draft"); // never created as verified
        Refused(db => { var d = Draft(); db.Attach(d); d.Revision = 2; d.ExpiryDate = new DateOnly(2040, 1, 1); }, "certificate draft"); // the declaration is fixed
        Refused(db => { var d = Draft(); db.Attach(d); d.Revision = 2; d.PersonId = Guid.NewGuid(); }, "certificate draft"); // another person
        Refused(db => { var d = Draft(); db.Attach(d); d.State = "WITHDRAWN"; }, "certificate draft"); // without its revision
        Refused(db => { var d = Draft("VERIFIED"); db.Attach(d); d.Revision = 2; d.State = "DRAFT"; }, "certificate draft"); // decided once
        Refused(db => { var d = Draft(); db.Attach(d); db.Remove(d); }, "certificate draft");
        Refused(db => { var f = new CrewCredentialDraftFile { TenantId = Tenant, Id = Guid.NewGuid(), DraftId = Guid.NewGuid(), Mime = "image/png", Length = 1, Checksum = new('A', 64), State = "CleanTransport" };
            db.Attach(f); f.Checksum = new('B', 64); }, "draft files");
    }

    [Fact]
    [Trait("Requirement", "NP-06")]
    public void A_correction_request_is_answered_once_and_its_text_never_changes()
    {
        Refused(db => db.Add(Request("DONE")), "correction request");
        Refused(db => { var r = Request(); db.Attach(r); r.Revision = 2; r.Requested = "FICTIONAL changed"; }, "correction request");
        Refused(db => { var r = Request("DECLINED"); db.Attach(r); r.Revision = 2; r.State = "OPEN"; }, "correction request");
        Refused(db => { var r = Request(); db.Attach(r); db.Remove(r); }, "correction request");
    }

    [Fact]
    [Trait("Requirement", "NP-09")]
    public void A_starter_copy_record_is_never_changed()
    {
        Refused(db => { var c = new RiskStarterCopy { TenantId = Tenant, Id = Guid.NewGuid(), StarterCode = "RM-STARTER-5X5", StarterVersion = "v", TargetId = Guid.NewGuid() }; db.Attach(c); c.TargetId = Guid.NewGuid(); }, "starter copy");
    }
}
