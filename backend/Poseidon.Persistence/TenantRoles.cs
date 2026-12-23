using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// UAT5-ACCESS (54.02 Rev4 paragraphs 43-66, 187-210, 220): a governed tenant role. Code and the automated marker are fixed at creation;
// the access content lives in immutable-once-published revisions. PublishedRevision is the one effective revision (null until the first
// independent publication). Roles are never deleted; history is kept.
public sealed class TenantRole : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    // AI / automation / integration role: capped at Create, never a decision right.
    public bool Automated { get; set; }
    public int? PublishedRevision { get; set; }
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string Provenance { get; set; } = "Operator";
    // UXF-10: set once when the role is retired (TenantRolePolicy.RetireRefusal); a retired role is kept with its history and never assigned again.
    public DateTimeOffset? RetiredAt { get; set; }
    public string? RetiredBy { get; set; }
    // The administrator's retire reason (1-1000). Never copied into audit summaries.
    public string? RetireReason { get; set; }
    public uint Version { get; set; }
}

// One revision of a tenant role. A Draft is edited only by its author; Published content is frozen; a later publication supersedes it.
// Grants is the canonical "module=Level" text, Permissions the exact server permissions derived from it (frozen at publication).
public sealed class TenantRoleRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid RoleId { get; set; }
    public int Revision { get; set; }
    public required string State { get; set; }
    public required string Grants { get; set; }
    public required string Permissions { get; set; }
    public required string ContentHash { get; set; }
    // The change reason written by the author (1-1000). Never copied into audit summaries.
    public required string Reason { get; set; }
    // The revision this draft was opened from (revise or rollback); null for the first revision.
    public int? SourceRevision { get; set; }
    public required string AuthorId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string? PublishedBy { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    // SYSADMIN-02: true when the tenant's system administrator approved its own work (SystemAdministratorSelfApproval); set only with the approval.
    public bool SelfApproved { get; set; }
    public string? ClosedBy { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public uint Version { get; set; }
}

// Assignment of a tenant role to an admin-provisioned membership. Ended by removal (kept as history); a new assignment is a new row.
public sealed class TenantRoleAssignment : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid RoleId { get; set; }
    public Guid MembershipId { get; set; }
    public required string Status { get; set; }
    public required string AssignedBy { get; set; }
    public DateTimeOffset AssignedAt { get; set; }
    public string? RemovedBy { get; set; }
    public DateTimeOffset? RemovedAt { get; set; }
    public uint Version { get; set; }
}

public static class TenantRoleStorage
{
    internal static readonly string[] Provenances = ["Operator", "SyntheticUnverified"];

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<TenantRole>(b =>
        {
            b.ToTable("TenantRoles", AccountMembershipStorage.IdentitySchema, t => t.HasCheckConstraint("CK_TenantRoles_Closed",
                "\"Code\" ~ '^[A-Z][A-Z0-9_]{2,63}$' AND length(\"Name\") BETWEEN 1 AND 120 AND length(\"CreatedBy\") > 0 AND " +
                "(\"PublishedRevision\" IS NULL OR \"PublishedRevision\" >= 1) AND \"Provenance\" IN ('Operator','SyntheticUnverified') AND " +
                "(\"Provenance\" = 'Operator' OR \"PublishedRevision\" IS NULL) AND " +
                "((\"RetiredAt\" IS NULL AND \"RetiredBy\" IS NULL AND \"RetireReason\" IS NULL) OR " +
                "(\"RetiredAt\" IS NOT NULL AND length(\"RetiredBy\") > 0 AND length(\"RetireReason\") BETWEEN 1 AND 1000 AND \"Provenance\" = 'Operator'))"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasDatabaseName("IX_TenantRoles_Code");
            b.Property(x => x.Code).HasMaxLength(64);
            b.Property(x => x.Name).HasMaxLength(120);
            b.Property(x => x.CreatedBy).HasMaxLength(200);
            b.Property(x => x.Provenance).HasMaxLength(32);
            b.Property(x => x.RetiredBy).HasMaxLength(200);
            b.Property(x => x.RetireReason).HasMaxLength(1000);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_TenantRoles_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<TenantRoleRevision>(b =>
        {
            b.ToTable("TenantRoleRevisions", AccountMembershipStorage.IdentitySchema, t => t.HasCheckConstraint("CK_TenantRoleRevisions_Closed",
                "\"Revision\" >= 1 AND \"State\" IN ('Draft','Published','Superseded','Discarded') AND length(\"ContentHash\") = 64 AND " +
                "length(\"Reason\") BETWEEN 1 AND 1000 AND length(\"AuthorId\") > 0 AND (\"SourceRevision\" IS NULL OR \"SourceRevision\" >= 1) AND " +
                "((\"State\" = 'Draft' AND \"PublishedBy\" IS NULL AND \"PublishedAt\" IS NULL AND \"ClosedAt\" IS NULL) OR " +
                "(\"State\" = 'Discarded' AND \"PublishedBy\" IS NULL AND \"ClosedAt\" IS NOT NULL) OR " +
                "(\"State\" IN ('Published','Superseded') AND \"PublishedBy\" IS NOT NULL AND \"PublishedAt\" IS NOT NULL AND (\"PublishedBy\" <> \"AuthorId\" OR \"SelfApproved\") AND " +
                "length(\"Grants\") > 0)) AND (NOT \"SelfApproved\" OR \"PublishedBy\" = \"AuthorId\")"));
            b.HasKey(x => new { x.TenantId, x.RoleId, x.Revision });
            // At most one open draft and one effective revision per role.
            b.HasIndex(x => new { x.TenantId, x.RoleId }).IsUnique().HasFilter("\"State\" = 'Draft'").HasDatabaseName("IX_TenantRoleRevisions_Draft");
            b.HasIndex(x => new { x.TenantId, x.RoleId, x.State }).IsUnique().HasFilter("\"State\" = 'Published'").HasDatabaseName("IX_TenantRoleRevisions_Published");
            b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.Grants).HasMaxLength(512);
            b.Property(x => x.Permissions).HasColumnType("text");
            b.Property(x => x.ContentHash).HasMaxLength(64);
            b.Property(x => x.Reason).HasMaxLength(1000);
            b.Property(x => x.AuthorId).HasMaxLength(200);
            b.Property(x => x.PublishedBy).HasMaxLength(200);
            b.Property(x => x.ClosedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<TenantRole>().WithMany().HasForeignKey(x => new { x.TenantId, x.RoleId }).HasConstraintName("FK_TenantRoleRevisions_Role").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<TenantRoleAssignment>(b =>
        {
            b.ToTable("TenantRoleAssignments", AccountMembershipStorage.IdentitySchema, t => t.HasCheckConstraint("CK_TenantRoleAssignments_Closed",
                "\"Status\" IN ('Active','Removed') AND length(\"AssignedBy\") > 0 AND " +
                "((\"Status\" = 'Active' AND \"RemovedAt\" IS NULL AND \"RemovedBy\" IS NULL) OR (\"Status\" = 'Removed' AND \"RemovedAt\" IS NOT NULL AND \"RemovedBy\" IS NOT NULL))"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.RoleId, x.MembershipId }).IsUnique().HasFilter("\"Status\" = 'Active'").HasDatabaseName("IX_TenantRoleAssignments_Active");
            b.HasIndex(x => new { x.TenantId, x.MembershipId, x.Status }).HasDatabaseName("IX_TenantRoleAssignments_Membership");
            b.Property(x => x.Status).HasMaxLength(16);
            b.Property(x => x.AssignedBy).HasMaxLength(200);
            b.Property(x => x.RemovedBy).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<TenantRole>().WithMany().HasForeignKey(x => new { x.TenantId, x.RoleId }).HasConstraintName("FK_TenantRoleAssignments_Role").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<AccountMembership>().WithMany().HasForeignKey(x => new { x.TenantId, x.MembershipId }).HasConstraintName("FK_TenantRoleAssignments_Membership").OnDelete(DeleteBehavior.Restrict);
        });
    }

    // Application-level lifecycle guard; the CHECK constraints above are the second line.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        foreach (var entry in changes)
        {
            switch (entry.Entity)
            {
                case TenantRole role:
                    if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Tenant roles are never deleted.");
                    if (!TenantRolePolicy.ValidCode(role.Code) || !TenantRolePolicy.ValidName(role.Name) || !Provenances.Contains(role.Provenance))
                        throw new InvalidOperationException("Tenant role identity is outside its closed contract.");
                    if (entry.State == EntityState.Added && role.PublishedRevision != null) throw new InvalidOperationException("A tenant role starts unpublished.");
                    if (entry.State == EntityState.Added && (role.RetiredAt != null || role.RetiredBy != null || role.RetireReason != null))
                        throw new InvalidOperationException("A tenant role starts in force.");
                    if (entry.State == EntityState.Modified && entry.Property(nameof(TenantRole.RetiredAt)).IsModified)
                    {
                        // UXF-10: retire is a one-way change of the retire columns only, on an operator role.
                        if (entry.Property(nameof(TenantRole.RetiredAt)).OriginalValue != null || role.RetiredAt == null || role.RetiredBy is not { Length: > 0 } ||
                            !TenantRolePolicy.ValidReason(role.RetireReason) || role.Provenance != "Operator" ||
                            entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not (nameof(TenantRole.RetiredAt) or nameof(TenantRole.RetiredBy) or
                                nameof(TenantRole.RetireReason) or nameof(TenantRole.Version))))
                            throw new InvalidOperationException("A tenant role is retired once, by its retire columns only.");
                        break;
                    }
                    if (entry.State == EntityState.Modified)
                    {
                        if (role.RetiredAt != null) throw new InvalidOperationException("A retired tenant role does not change.");
                        // Only the effective revision pointer moves, and only forward.
                        if (entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not (nameof(TenantRole.PublishedRevision) or nameof(TenantRole.Version))))
                            throw new InvalidOperationException("Tenant role code, name and automated marker are immutable.");
                        var before = (int?)entry.Property(nameof(TenantRole.PublishedRevision)).OriginalValue;
                        if (role.PublishedRevision is not { } after || before is { } b && after <= b || role.Provenance != "Operator")
                            throw new InvalidOperationException("The effective revision of a tenant role only moves forward.");
                    }
                    break;
                case TenantRoleRevision revision:
                    if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Tenant role revisions are never deleted.");
                    if (!TenantRolePolicy.States.Contains(revision.State)) throw new InvalidOperationException("Tenant role revision state is outside its closed contract.");
                    try { TenantRolePolicy.Parse(revision.Grants); }
                    catch (FormatException) { throw new InvalidOperationException("Tenant role grants are outside their closed form."); }
                    if (entry.State == EntityState.Added && revision.State != TenantRolePolicy.Draft) throw new InvalidOperationException("A tenant role revision starts as a draft.");
                    if (entry.State == EntityState.Modified)
                    {
                        var before = (string)entry.Property(nameof(TenantRoleRevision.State)).OriginalValue!;
                        string[] content = [nameof(TenantRoleRevision.Grants), nameof(TenantRoleRevision.Permissions), nameof(TenantRoleRevision.ContentHash),
                            nameof(TenantRoleRevision.Reason), nameof(TenantRoleRevision.SavedAt), nameof(TenantRoleRevision.Version)];
                        string[] publish = [nameof(TenantRoleRevision.State), nameof(TenantRoleRevision.PublishedBy), nameof(TenantRoleRevision.PublishedAt),
                            nameof(TenantRoleRevision.SelfApproved), nameof(TenantRoleRevision.Version)];
                        string[] close = [nameof(TenantRoleRevision.State), nameof(TenantRoleRevision.ClosedBy), nameof(TenantRoleRevision.ClosedAt), nameof(TenantRoleRevision.Version)];
                        bool Only(string[] names) => entry.Properties.All(p => !p.IsModified || names.Contains(p.Metadata.Name));
                        var valid = (before, revision.State) switch
                        {
                            (TenantRolePolicy.Draft, TenantRolePolicy.Draft) => Only(content),
                            (TenantRolePolicy.Draft, TenantRolePolicy.Published) => Only(publish) && revision.PublishedBy is { Length: > 0 } by && (by != revision.AuthorId) != revision.SelfApproved,
                            (TenantRolePolicy.Draft, TenantRolePolicy.Discarded) => Only(close),
                            (TenantRolePolicy.Published, TenantRolePolicy.Superseded) => Only(close),
                            _ => false
                        };
                        if (!valid) throw new InvalidOperationException("Published tenant role content is frozen; a change is a new revision.");
                    }
                    break;
                case TenantRoleAssignment assignment:
                    if (entry.State == EntityState.Deleted) throw new InvalidOperationException("Role assignment history is never deleted.");
                    if (entry.State == EntityState.Added && (assignment.Status != TenantRolePolicy.AssignmentActive || assignment.RemovedAt != null))
                        throw new InvalidOperationException("A role assignment starts active.");
                    if (entry.State == EntityState.Modified && ((string)entry.Property(nameof(TenantRoleAssignment.Status)).OriginalValue! != TenantRolePolicy.AssignmentActive ||
                        assignment.Status != TenantRolePolicy.AssignmentRemoved || entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not
                            (nameof(TenantRoleAssignment.Status) or nameof(TenantRoleAssignment.RemovedBy) or nameof(TenantRoleAssignment.RemovedAt) or nameof(TenantRoleAssignment.Version)))))
                        throw new InvalidOperationException("A role assignment is removed once; it never reopens.");
                    break;
            }
        }
    }

    /// <summary>
    /// Server-side permissions added by the published tenant roles assigned to one membership. Frozen published snapshot, re-checked
    /// against the module mapping and the automated cap; the caller still passes the result through the trusted allow-list.
    /// </summary>
    public static async Task<string[]> EffectivePermissionsAsync(PoseidonDbContext db, Guid membershipId, CancellationToken ct)
    {
        var rows = await db.TenantRoleAssignments.AsNoTracking().Where(a => a.MembershipId == membershipId && a.Status == TenantRolePolicy.AssignmentActive)
            .Join(db.TenantRoles.AsNoTracking().Where(r => r.RetiredAt == null), a => a.RoleId, r => r.Id, (a, r) => new { r.Id, r.Automated, r.PublishedRevision })
            .Join(db.TenantRoleRevisions.AsNoTracking().Where(v => v.State == TenantRolePolicy.Published), x => x.Id, v => v.RoleId,
                (x, v) => new { x.Automated, x.PublishedRevision, v.Revision, v.Grants, v.Permissions })
            .Take(64).ToArrayAsync(ct);
        var result = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var row in rows.Where(r => r.PublishedRevision == r.Revision))
            result.UnionWith(Frozen(row.Automated, row.Grants, row.Permissions));
        return [.. result];
    }

    // The frozen published permissions of one revision, re-checked against the module mapping and the automated cap.
    private static IEnumerable<string> Frozen(bool automated, string canonicalGrants, string permissions)
    {
        var grants = TenantRolePolicy.Parse(canonicalGrants);
        foreach (var p in MembershipGrantPolicy.Split(permissions))
            if (TenantRolePolicy.Classify(p) is { } c && c.Level <= grants[c.Module] &&
                !(automated && (grants[c.Module] > AccessLevel.Create || TenantRolePolicy.IsApproval(p))))
                yield return p;
    }

    /// <summary>
    /// IDENTITY-LOCAL-01: published permissions per role (same frozen snapshot and checks as <see cref="EffectivePermissionsAsync"/>).
    /// A role without a current published revision maps to an empty set. Used for user-group roles.
    /// </summary>
    public static async Task<Dictionary<Guid, string[]>> PublishedPermissionsAsync(PoseidonDbContext db, IReadOnlyCollection<Guid> roleIds, CancellationToken ct)
    {
        if (roleIds.Count == 0) return [];
        var ids = roleIds.Distinct().Take(256).ToArray();
        var rows = await db.TenantRoles.AsNoTracking().Where(r => ids.Contains(r.Id) && r.RetiredAt == null)
            .Join(db.TenantRoleRevisions.AsNoTracking().Where(v => v.State == TenantRolePolicy.Published), r => r.Id, v => v.RoleId,
                (r, v) => new { r.Id, r.Automated, r.PublishedRevision, r.Provenance, v.Revision, v.Grants, v.Permissions })
            .ToArrayAsync(ct);
        var result = ids.ToDictionary(id => id, _ => Array.Empty<string>());
        foreach (var row in rows.Where(r => r.PublishedRevision == r.Revision && r.Provenance == "Operator"))
            result[row.Id] = [.. Frozen(row.Automated, row.Grants, row.Permissions).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        return result;
    }
}
