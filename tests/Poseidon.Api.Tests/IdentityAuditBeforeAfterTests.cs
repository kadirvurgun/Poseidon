using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// CI run 49137011593 (commit c9ec22fb) gate regression: AUDIT_BEFORE_AFTER_UNPROVEN on every notice-writing decision
// (InboxNotice added by a decision, marked read by its recipient) and on the identity rows (UserGroup, IdentityProvider,
// IdentityPolicyRevision added/changed), plus AUDIT_RESOURCE_INVALID on the identity policy (no resource). Every row is run
// through the unchanged CriticalWriteCoverageCapture.BeforeAfter rule. Projection-only EF tracking: no connection opens, no
// SaveChanges, no persisted audit rows or runtime coverage evidence.
[Trait("Requirement", "IDENTITY-LOCAL-01")]
[Trait("Requirement", "UAT4-NOTIFY")]
public sealed class IdentityAuditBeforeAfterTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);

    private static PoseidonDbContext Db()
    {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>();
        options.UseNpgsql(_ => { });
        return new PoseidonDbContext(options.Options, Tenant, new("synthetic-projection", "System", "synthetic-projection"));
    }

    private static (AuditEvent Row, Dictionary<string, JsonElement> Fields) Row(EntityEntry entry, string command)
    {
        var type = typeof(PoseidonDbContext).Assembly.GetType("Poseidon.Persistence.AuditMetadata", throwOnError: true)!;
        var projection = type.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, [entry, null, new AuditCommandContext(command, "PREPARATION_COMMAND"), true])!;
        T? Get<T>(string name) => (T?)type.GetProperty(name)!.GetValue(projection);
        var row = new AuditEvent
        {
            Id = Guid.NewGuid(), TenantId = Tenant, ActorId = "synthetic", ActorType = "User", Action = entry.State.ToString(),
            EntityType = entry.Metadata.ClrType.Name, EntityId = "synthetic", CorrelationId = "synthetic-identity-correlation",
            ResourceId = Get<Guid?>("ResourceId"), VesselId = Get<Guid?>("VesselId"),
            BeforeVersion = entry.State == EntityState.Modified && entry.Metadata.FindProperty("Version") != null ? (uint?)entry.Property("Version").OriginalValue : null,
            BeforeRevision = Get<long?>("BeforeRevision"), AfterRevision = Get<long?>("AfterRevision"), ChangeSummary = Get<string>("Summary")
        };
        Assert.True(row.ChangeSummary!.Length <= 2048);
        Assert.NotNull(row.ResourceId);
        Assert.NotEqual(Guid.Empty, row.ResourceId);
        using var summary = JsonDocument.Parse(row.ChangeSummary);
        Assert.True(summary.RootElement.GetArrayLength() <= 20);
        return (row, summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!, x => x.Clone(), StringComparer.Ordinal));
    }

    private static bool Proven(EntityEntry entry, string command)
    {
        var (row, fields) = Row(entry, command);
        return CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields);
    }

    private static EntityEntry Added(PoseidonDbContext db, object entity) { var e = db.Entry(entity); e.State = EntityState.Added; return e; }

    [Fact]
    public void A_notice_is_proven_when_a_decision_adds_it_and_when_its_recipient_reads_it()
    {
        using var db = Db();
        InboxNotice Notice() => new() { TenantId = Tenant, Id = Guid.NewGuid(), RecipientId = Guid.NewGuid(), Topic = WorkflowNoticePolicy.Topics[0],
            RecordKind = WorkflowNoticePolicy.Kinds[0], RecordId = Guid.NewGuid(), RecordState = "Returned", Route = "/app/fictional", DedupeKey = "fictional", CreatedAt = T0, Version = 7 };
        Assert.True(Proven(Added(db, Notice()), "TenantDefinitionDecide"));
        var notice = Notice();
        var entry = db.Attach(notice);
        notice.ReadAt = T0.AddMinutes(1); entry.DetectChanges();
        Assert.Equal(EntityState.Modified, entry.State);
        var (row, fields) = Row(entry, "InboxNoticeMarkRead");
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields));
        Assert.Equal(("Unread", "Read"), (fields["ReadState"].GetProperty("before").GetString(), fields["ReadState"].GetProperty("after").GetString()));
        Assert.Equal("OwnerReference", fields["Binding"].GetProperty("before").GetString());
        Assert.DoesNotContain("/app/fictional", row.ChangeSummary, StringComparison.Ordinal);
    }

    [Fact]
    public void Identity_rows_added_and_changed_by_web_commands_are_proven_and_name_their_resource()
    {
        using var db = Db();
        UserGroup Group() => new() { TenantId = Tenant, Id = Guid.NewGuid(), Code = "FIC_GROUP", Name = "Fictional", Status = "Active", CreatedBy = "synthetic", CreatedAt = T0, Version = 3 };
        Assert.True(Proven(Added(db, Group()), "UserGroupCreate"));
        var group = Group(); var groupEntry = db.Attach(group);
        group.Status = "Retired"; groupEntry.DetectChanges();
        Assert.True(Proven(groupEntry, "UserGroupUpdate"));

        var title = new JobTitle { TenantId = Tenant, Id = Guid.NewGuid(), Code = "FIC_TITLE", Name = "Fictional", Status = "Active", CreatedBy = "synthetic", CreatedAt = T0, Version = 4 };
        Assert.True(Proven(Added(db, title), "JobTitleCreate"));

        var provider = new IdentityProvider { TenantId = Tenant, Id = Guid.NewGuid(), Kind = LocalIdentityPolicy.ProviderLdap, Code = "FIC_LDAP", DisplayName = "Fictional",
            Enabled = true, CreatedBy = "synthetic", CreatedAt = T0, UpdatedBy = "synthetic", Version = 5 };
        Assert.True(Proven(Added(db, provider), "CreateIdentityProvider"));
        var providerEntry = db.Attach(new IdentityProvider { TenantId = Tenant, Id = Guid.NewGuid(), Kind = LocalIdentityPolicy.ProviderLdap, Code = "FIC_LDAP2",
            DisplayName = "Fictional", Enabled = true, CreatedBy = "synthetic", CreatedAt = T0, UpdatedBy = "synthetic", Version = 6 });
        providerEntry.Entity.Enabled = false; providerEntry.DetectChanges();
        Assert.True(Proven(providerEntry, "UpdateIdentityProvider"));

        IdentityPolicyRevision Policy(int revision) => new() { TenantId = Tenant, Revision = revision, State = "Draft", MfaMode = LocalIdentityPolicy.Defaults.MfaMode,
            Reason = "Fictional", AuthorId = Guid.NewGuid().ToString("D"), CreatedAt = T0, Version = 8 };
        var (added, _) = Row(Added(db, Policy(1)), "IdentityPolicyDraftSave");
        Assert.Equal(Tenant, added.ResourceId);
        Assert.True(Proven(Added(db, Policy(2)), "IdentityPolicyDraftSave"));
        var policy = Policy(3); var policyEntry = db.Attach(policy);
        policy.State = "Rejected"; policy.DecidedBy = Guid.NewGuid().ToString("D"); policy.DecidedAt = T0; policyEntry.DetectChanges();
        Assert.True(Proven(policyEntry, "IdentityPolicyReject"));

        var credential = new LocalCredential { TenantId = Tenant, AccountId = Guid.NewGuid(), LoginName = "fictional@example.invalid", Email = "fictional@example.invalid",
            Status = "Active", FailedAttempts = 3, CreatedBy = "synthetic", CreatedAt = T0, Version = 9 };
        var credentialEntry = db.Attach(credential);
        credential.FailedAttempts = 0; credentialEntry.DetectChanges();
        Assert.True(Proven(credentialEntry, "UnlockIdentityAccount"));

        var member = db.Attach(new UserGroupMember { TenantId = Tenant, GroupId = Guid.NewGuid(), MembershipId = Guid.NewGuid(), AddedBy = "synthetic", AddedAt = T0 });
        member.State = EntityState.Deleted;
        Assert.True(Proven(member, "UserGroupMemberRemove"));

        var setting = new PlatformSetting { TenantId = Tenant, TenancyMode = LocalIdentityStorage.MultiTenant, DefaultTenantId = Tenant, UpdatedBy = "synthetic", UpdatedAt = T0, Version = 10 };
        Assert.True(Proven(Added(db, setting), "PlatformSettingsSave"));
    }

    // DEF-GRID-20261215: the removal of an unused definition names its resource, keeps its closed status as the before side and
    // never copies a code or a name.
    [Fact]
    public void A_deleted_definition_is_summarised_by_its_closed_before_side_without_its_texts()
    {
        using var db = Db();
        var rows = new (object Row, string Command)[]
        {
            (new JobTitle { TenantId = Tenant, Id = Guid.NewGuid(), Code = "FIC_SECRET", Name = "FIC_SECRET", Status = "Active", CreatedBy = "synthetic", CreatedAt = T0, Version = 4 }, "JobTitleDelete"),
            (new UserGroup { TenantId = Tenant, Id = Guid.NewGuid(), Code = "FIC_SECRET", Name = "FIC_SECRET", Status = "Active", CreatedBy = "synthetic", CreatedAt = T0, Version = 4 }, "UserGroupDelete"),
            (new IdentityProvider { TenantId = Tenant, Id = Guid.NewGuid(), Kind = LocalIdentityPolicy.ProviderLdap, Code = "FIC_SECRET", DisplayName = "FIC_SECRET", CreatedBy = "synthetic", CreatedAt = T0, UpdatedBy = "synthetic", Version = 4 }, "DeleteIdentityProvider"),
            (new Vessel { TenantId = Tenant, Id = Guid.NewGuid(), Code = "FIC_SECRET", Name = "FIC_SECRET", Status = "Active", Version = 4 }, "DeleteVessel"),
        };
        foreach (var (row, command) in rows)
        {
            var entry = db.Attach(row);
            entry.State = EntityState.Deleted;
            var (audit, _) = Row(entry, command);
            Assert.Equal("Deleted", audit.Action);
            Assert.DoesNotContain("FIC_SECRET", audit.ChangeSummary, StringComparison.Ordinal);
        }
    }
}
