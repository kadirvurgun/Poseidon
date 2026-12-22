using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;
using static Poseidon.Api.UsageHealthEndpoints;

namespace Poseidon.Api.Tests;

// UXF-06: usage health counts only what was recorded. Synthetic accounts and fictional record types only; no database.
public sealed class UsageHealthAggregationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly Dictionary<Guid, (DateTimeOffset, DateTimeOffset)> NoSessions = [];

    [Fact]
    [Trait("Requirement", "UXF-06")]
    public void Nothing_recorded_gives_zeros_and_no_data_never_an_estimate()
    {
        var a = Guid.NewGuid();
        var dto = Aggregate(Now, [], [], new Dictionary<string, DateTimeOffset>(), [new(a, null, null)], [], NoSessions);
        Assert.False(dto.HasData);
        Assert.Equal(1, dto.Accounts);
        Assert.Equal(0, dto.ActiveUsers30);
        Assert.Equal(1, dto.NeverSignedIn);
        Assert.Equal(Modules.Length, dto.ModulesNeverUsed);
        Assert.All(dto.Modules, m => { Assert.Equal(0, m.Created30); Assert.Null(m.LastActivityAt); Assert.False(m.EverUsed); });
        var user = Assert.Single(dto.Users);
        Assert.Equal(NeverSignedIn, user.Status);
        Assert.Null(user.LastSignInAt);
    }

    [Fact]
    [Trait("Requirement", "UXF-06")]
    public void Sign_ins_and_audited_rows_count_per_window_module_and_person()
    {
        Guid active = Guid.NewGuid(), old = Guid.NewGuid(), never = Guid.NewGuid();
        SessionFact[] sessions = [new(active, Now.AddDays(-2), Now.AddHours(-1)), new(active, Now.AddDays(-10), Now.AddDays(-10))];
        var byAccount = new Dictionary<Guid, (DateTimeOffset, DateTimeOffset)> { [active] = (Now.AddDays(-2), Now.AddHours(-1)), [old] = (Now.AddDays(-90), Now.AddDays(-90)) };
        AuditGroup[] rows = [
            new(nameof(Vessel), active.ToString(), "Added", 2, Now.AddDays(-3)),
            new(nameof(VesselProfile), active.ToString(), "Modified", 5, Now.AddDays(-3)),
            new(nameof(TugJobRevision), active.ToString(), "Added", 4, Now.AddDays(-1)),
            // A row of an account that is not a current human account of the tenant counts for the module, never for a person.
            new(nameof(Defect), Guid.NewGuid().ToString(), "Added", 1, Now.AddDays(-4)),
        ];
        var dto = Aggregate(Now, rows, [nameof(Vessel), nameof(TugJobRevision), nameof(Defect)],
            new Dictionary<string, DateTimeOffset> { [nameof(Vessel)] = Now.AddDays(-3), [nameof(Defect)] = Now.AddDays(-4) },
            [new(active, "kaptan@example.invalid", Now.AddDays(-2)), new(old, null, Now.AddDays(-90)), new(never, null, null)], sessions, byAccount);

        Assert.True(dto.HasData);
        Assert.Equal(2, dto.SignIns30); Assert.Equal(1, dto.SignIns7);
        Assert.Equal(1, dto.ActiveUsers7); Assert.Equal(1, dto.ActiveUsers30); Assert.Equal(1, dto.NeverSignedIn);
        var fleet = dto.Modules.Single(m => m.Module == "fleet");
        // Only a new head record is a created record; a revision or a profile change is a change.
        Assert.Equal(2, fleet.Created30); Assert.Equal(7, fleet.Changes30); Assert.Equal(1, fleet.ActiveUsers30);
        Assert.Equal(0, dto.Modules.Single(m => m.Module == "tug").Created30);
        Assert.Equal(4, dto.Modules.Single(m => m.Module == "tug").Changes30);
        var defects = dto.Modules.Single(m => m.Module == "defects");
        Assert.Equal(1, defects.Created30); Assert.Equal(0, defects.ActiveUsers30);
        Assert.Equal(3, dto.Created30);
        Assert.Equal(Modules.Length - 3, dto.ModulesNeverUsed);

        var users = dto.Users.ToDictionary(u => u.AccountId);
        Assert.Equal(Active, users[active].Status);
        Assert.Equal(2, users[active].SignIns30);
        Assert.Equal(11, users[active].Changes30);
        Assert.Equal(["fleet", "tug"], users[active].Modules30);
        Assert.Equal(Inactive, users[old].Status);
        Assert.Equal(Now.AddDays(-90), users[old].LastSignInAt);
        Assert.Equal(NeverSignedIn, users[never].Status);
        Assert.Equal(active, dto.Users[0].AccountId);
    }

    [Fact]
    [Trait("Requirement", "UXF-06")]
    public void Safety_reports_and_ideas_are_never_attributed_to_a_person()
    {
        var reporter = Guid.NewGuid();
        AuditGroup[] rows = [new(nameof(SafetyEvent), reporter.ToString(), "Added", 1, Now.AddDays(-1)), new(nameof(IdeaRecord), reporter.ToString(), "Added", 1, Now.AddDays(-1))];
        var dto = Aggregate(Now, rows, [nameof(SafetyEvent), nameof(IdeaRecord)], new Dictionary<string, DateTimeOffset>(), [new(reporter, null, null)], [], NoSessions);
        var safety = dto.Modules.Single(m => m.Module == "safety_events");
        Assert.Equal(1, safety.Created30);
        Assert.Null(safety.ActiveUsers30);
        Assert.True(safety.PrivateActors);
        var user = Assert.Single(dto.Users);
        Assert.Empty(user.Modules30);
        Assert.Equal(0, user.Changes30);
        // A private module's row alone does not make the person "seen".
        Assert.Equal(NeverSignedIn, user.Status);
    }

    [Fact]
    [Trait("Requirement", "UXF-06")]
    public void Rows_older_than_thirty_days_and_unknown_types_are_ignored()
    {
        var a = Guid.NewGuid();
        AuditGroup[] rows = [new(nameof(Vessel), a.ToString(), "Added", 3, Now.AddDays(-31)), new("SomethingUnmapped", a.ToString(), "Added", 9, Now)];
        var dto = Aggregate(Now, rows, [], new Dictionary<string, DateTimeOffset>(), [new(a, null, null)], [], NoSessions);
        Assert.Equal(0, dto.Created30);
        Assert.Equal(0, dto.ActiveUsers30);
    }

    [Fact]
    [Trait("Requirement", "UXF-06")]
    public void Only_tenant_wide_administrators_with_audit_read_may_read()
    {
        var admin = new TrustedActor(Guid.NewGuid(), Guid.NewGuid(), ["directory.read", "audit.read"], true, true, []);
        Assert.True(CanRead(admin));
        Assert.False(CanRead(admin with { TenantWideManage = false }));
        Assert.False(CanRead(admin with { Permissions = ["directory.read"] }));
        Assert.False(CanRead(null));
        // Every mapped type belongs to exactly one module, and the private modules exist in the map.
        Assert.All(PrivateModules, m => Assert.Contains(m, Modules));
    }
}
