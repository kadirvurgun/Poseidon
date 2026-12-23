using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// NP-14: payroll history is append-only, heads keep their identity and advance one revision, lines change only with their draft and an allotment
// instruction keeps what the seafarer asked for.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-14")]
public sealed class PayrollStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000a1401");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    [Fact]
    public void History_is_never_changed_and_heads_and_allotments_are_never_deleted()
    {
        foreach (var state in new[] { EntityState.Modified, EntityState.Deleted }) { using var db = Context(); db.Entry(new PayrollEvent { TenantId = Tenant, Id = Guid.NewGuid() }).State = state; Assert.Throws<InvalidOperationException>(() => db.SaveChanges()); }
        object[] heads = [new WageScale { TenantId = Tenant, Id = Guid.NewGuid() }, new PayrollStatement { TenantId = Tenant, Id = Guid.NewGuid() }, new ExpenseClaim { TenantId = Tenant, Id = Guid.NewGuid() },
            new Allotment { TenantId = Tenant, Id = Guid.NewGuid() }];
        foreach (var row in heads) { using var db = Context(); db.Entry(row).State = EntityState.Deleted; Assert.Throws<InvalidOperationException>(() => db.SaveChanges()); }
    }

    [Fact]
    public void A_statement_moves_one_revision_at_a_time_and_keeps_its_person_and_vessel()
    {
        foreach (var change in new Action<PayrollStatement>[] { s => s.Notes = "x", s => s.Revision = 3, s => { s.Revision = 2; s.PersonId = Guid.NewGuid(); }, s => { s.Revision = 2; s.VesselId = Guid.NewGuid(); }, s => { s.Revision = 2; s.CreatedBy = Guid.NewGuid(); } })
        {
            using var db = Context(); var row = new PayrollStatement { TenantId = Tenant, Id = Guid.NewGuid(), PersonId = Guid.NewGuid(), VesselId = Guid.NewGuid(), Revision = 1 }; db.Attach(row); change(row);
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
    }

    [Fact]
    public void A_scale_keeps_its_series_and_version_number()
    {
        foreach (var change in new Action<WageScale>[] { s => { s.Revision = 2; s.SeriesId = Guid.NewGuid(); }, s => { s.Revision = 2; s.VersionNo = 2; } })
        {
            using var db = Context(); var row = new WageScale { TenantId = Tenant, Id = Guid.NewGuid(), SeriesId = Guid.NewGuid(), VersionNo = 1, Revision = 1 }; db.Attach(row); change(row);
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
    }

    [Fact]
    public void Lines_change_only_together_with_their_draft_head()
    {
        using (var db = Context())
        {
            // A line alone, without its head in the same save.
            db.Add(new PayrollStatementLine { TenantId = Tenant, StatementId = Guid.NewGuid(), LineNo = 1 }); Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
        using var approved = Context(); var head = new WageScale { TenantId = Tenant, Id = Guid.NewGuid(), State = PayrollPolicy.Approved, Revision = 1 }; approved.Attach(head);
        head.Revision = 2; approved.Add(new WageScaleLine { TenantId = Tenant, ScaleId = head.Id, LineNo = 1, Rank = "R", Component = "BASIC" });
        Assert.Throws<InvalidOperationException>(() => approved.SaveChanges());
    }

    [Fact]
    public void An_allotment_is_decided_once_and_its_content_never_changes()
    {
        foreach (var change in new Action<Allotment>[] { a => { a.Revision = 2; a.Amount = 999; }, a => { a.Revision = 2; a.Beneficiary = "FICTIONAL other"; }, a => { a.Revision = 2; a.PersonId = Guid.NewGuid(); }, a => a.State = PayrollPolicy.Active })
        {
            using var db = Context(); var row = new Allotment { TenantId = Tenant, Id = Guid.NewGuid(), State = PayrollPolicy.Requested, Amount = 1, Beneficiary = "FICTIONAL", Revision = 1 }; db.Attach(row); change(row);
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        }
        using var ended = Context(); var done = new Allotment { TenantId = Tenant, Id = Guid.NewGuid(), State = PayrollPolicy.Ended, Revision = 2 }; ended.Attach(done);
        done.Revision = 3; done.State = PayrollPolicy.Active; Assert.Throws<InvalidOperationException>(() => ended.SaveChanges());
    }

    [Fact]
    public void The_payroll_model_stores_unknown_as_null_and_needs_a_known_account_to_submit()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model; var statement = model.FindEntityType(typeof(PayrollStatement))!;
        foreach (var name in new[] { "Gross", "Earnings", "Deductions", "Reimbursed", "Net" }) Assert.True(statement.FindProperty(name)!.IsNullable, name);
        var checks = statement.GetCheckConstraints().Select(c => c.Name).ToArray();
        Assert.Contains("CK_PayrollStatement_Known", checks);
        Assert.True(model.FindEntityType(typeof(PayrollStatementLine))!.FindProperty("Amount")!.IsNullable);
        Assert.Equal("payroll", statement.GetSchema());
    }
}
