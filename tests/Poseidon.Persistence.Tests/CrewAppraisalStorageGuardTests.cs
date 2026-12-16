using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// NP-11 B. Every refusal comes before any database access.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-11")]
public sealed class CrewAppraisalStorageGuardTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static CrewAppraisal Appraisal(string state = "DRAFT") => new() { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), PersonId = Guid.NewGuid(), TemplateId = Guid.NewGuid(), AppraiserId = Guid.NewGuid(), State = state, Hash = new('A', 64) };
    private static CrewAppraisalRevision Revision(CrewAppraisal r, long revision) => new() { TenantId = r.TenantId, VesselId = r.VesselId, AppraisalId = r.Id, Revision = revision, State = r.State, Hash = r.Hash };
    private static AppraisalTemplate Template(string state = "DRAFT") => new() { TenantId = Tenant, Id = Guid.NewGuid(), Code = "FIC", State = state, Hash = new('A', 64) };
    private static AppraisalTemplateRevision Revision(AppraisalTemplate r, long revision) => new() { TenantId = r.TenantId, TemplateId = r.Id, Revision = revision, State = r.State, Hash = r.Hash };
    private static void Refused(Action<PoseidonDbContext> arrange, string text = "apprais")
    {
        using var db = new PoseidonDbContext(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request")); arrange(db);
        Assert.Contains(text, Assert.IsType<InvalidOperationException>(Record.Exception(() => db.SaveChanges())).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_shared_appraisal_is_closed_and_every_change_has_its_revision()
    {
        Refused(db => db.Add(Appraisal())); Refused(db => { var r = Appraisal("CLOSED"); db.Add(r); db.Add(Revision(r, 1)); });
        Refused(db => { var r = Appraisal("SHARED"); db.Attach(r); r.Revision = 2; r.ContentJson = "{\"changed\":1}"; db.Add(Revision(r, 2)); }); // the words the person saw
        Refused(db => { var r = Appraisal("ACKNOWLEDGED"); db.Attach(r); r.Revision = 2; r.State = "DRAFT"; r.ContentJson = "{\"changed\":1}"; db.Add(Revision(r, 2)); }); // not together with the return
        Refused(db => { var r = Appraisal(); db.Attach(r); r.Revision = 2; r.PersonId = Guid.NewGuid(); db.Add(Revision(r, 2)); }); // another person
        Refused(db => { var r = Appraisal(); db.Attach(r); r.Revision = 2; r.AppraiserId = Guid.NewGuid(); db.Add(Revision(r, 2)); }); // another appraiser
        Refused(db => { var r = Appraisal("SHARED"); db.Attach(r); r.Revision = 2; r.AppraiserId = Guid.NewGuid(); var v = Revision(r, 2); v.Action = "REASSIGN"; db.Add(v); }); // a shown appraisal keeps its appraiser
        Refused(db => { var r = Appraisal(); db.Attach(r); db.Remove(r); }); Refused(db => { var v = Revision(Appraisal(), 1); db.Attach(v); v.Comment = "FICTIONAL changed later"; });
        Refused(db => { var t = new CrewAppraisalTraining { TenantId = Tenant, VesselId = Guid.NewGuid(), AppraisalId = Guid.NewGuid(), NeedId = Guid.NewGuid(), ItemId = Guid.NewGuid() }; db.Attach(t); db.Remove(t); });
    }

    [Fact]
    public void An_approved_template_is_never_edited()
    {
        Refused(db => db.Add(Template())); Refused(db => { var t = Template("APPROVED"); db.Add(t); db.Add(Revision(t, 1)); });
        Refused(db => { var t = Template("APPROVED"); db.Attach(t); t.Revision = 2; t.ContentJson = "{\"changed\":1}"; db.Add(Revision(t, 2)); });
        Refused(db => { var t = Template(); db.Attach(t); t.Revision = 2; t.Code = "OTHER"; db.Add(Revision(t, 2)); }); Refused(db => { var t = Template(); db.Attach(t); db.Remove(t); });
        Refused(db => { var v = Revision(Template(), 1); db.Attach(v); db.Remove(v); });
    }
}
