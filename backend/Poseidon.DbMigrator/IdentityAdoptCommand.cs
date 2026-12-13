using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

// IDENTITY-ADOPT (PO 13.12.2026): 'identity adopt-configured <tenant-code>' turns the operator configuration memberships of
// the built-in issuer (Authentication:Oidc:Memberships; Issuer urn:poseidon:local, Subject = account id) into database-managed
// memberships the administration screen can edit: the same account, membership, immutable grant revision and accepted
// invitation the screen's provisioning path produces, attributed to system:operator-cli through audited SaveChanges.
//
// Input: the configuration JSON on standard input, either the whole appsettings file or the Memberships array. It holds no
// secret. Ordering (no moment without an administrator): this command writes the database FIRST while the configuration
// still governs every listed identity; only after it reports an entry as adopted does the operator remove that entry from
// the configuration and restart the API, from which point the database grant governs. An entry that cannot be adopted
// (service identity, no fitting role bundle, ...) stays an operator entry; its lifecycle record is imported (as the screen's
// "import" does) so it is listed with the "Operatör yapılandırması" badge and nobody is invisible. Appointments do not block
// adoption: the operator moves them to Authentication:Oidc:AppointmentOverlays (duty data only, never an identity source).
//
// Idempotent: an adopted account is reported as already adopted; nothing is written twice. Output: one JSON line with
// account ids, closed reason codes and, for database-governed accounts, the role ids of their current grant (the role an
// overlay appointment must name, because a database actor's role context is its bundles' role ids). No issuer, subject,
// e-mail, name or permission is printed.
internal static class IdentityAdoptCommand
{
    public const string Verb = "adopt-configured";
    internal const string Adopted = "adopted", AlreadyAdopted = "already_adopted", Imported = "kept_in_configuration",
        AlreadyImported = "kept_in_configuration_present", Skipped = "skipped";
    internal const string Duplicate = "duplicate_configuration", ActorConflict = "actor_conflict", Revoked = "membership_revoked",
        BoundElsewhere = "identity_bound_other_tenant", InvalidEntry = "invalid_configuration";

    internal sealed record Input(ConfiguredMembershipEntry Entry, string? RoleContext);
    internal sealed record Outcome(Guid ActorId, string Result, string? Reason, string[]? RoleIds = null);

    // Parses the configuration JSON. Unknown members are ignored (the configuration has more keys than the grant); a member
    // that is not the expected type makes the entry invalid rather than guessing.
    internal static Input[] Parse(string json)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object)
        {
            if (!(Property(root, "Authentication") is { ValueKind: JsonValueKind.Object } auth && Property(auth, "Oidc") is { ValueKind: JsonValueKind.Object } oidc &&
                    Property(oidc, "Memberships") is { ValueKind: JsonValueKind.Array } list))
                return [];
            root = list;
        }
        if (root.ValueKind != JsonValueKind.Array) throw new FormatException("Expected the Memberships array or an appsettings object.");
        return root.EnumerateArray().Select(ParseOne).ToArray();
    }

    private static JsonElement? Property(JsonElement e, string name)
    {
        foreach (var p in e.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p.Value;
        return null;
    }

    private static string? Text(JsonElement e, string name) => Property(e, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;
    private static bool Flag(JsonElement e, string name) => Property(e, name) is { ValueKind: JsonValueKind.True };
    private static Guid IdOf(JsonElement e, string name) => Guid.TryParse(Text(e, name), out var id) ? id : Guid.Empty;

    private static Input ParseOne(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object)
            return new(new ConfiguredMembershipEntry(null, null, Guid.Empty, Guid.Empty, null, false, false, null, null, null), null);
        var permissions = Property(e, "Permissions") is { ValueKind: JsonValueKind.Array } p
            ? p.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : "").ToArray() : null;
        var vessels = Property(e, "VesselGrants") is { ValueKind: JsonValueKind.Array } v
            ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).Select(x => new VesselAccess(IdOf(x, "VesselId"), Flag(x, "CanEdit"))).ToArray() : null;
        var roles = Property(e, "RoleReferences") is { ValueKind: JsonValueKind.Array } r
            ? RoleContext(r.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : null).ToArray()) : null;
        var company = IdOf(e, "ActiveCompanyId");
        return new(new ConfiguredMembershipEntry(Text(e, "Issuer"), Text(e, "Subject"), IdOf(e, "ActorId"), IdOf(e, "TenantId"), permissions,
            Flag(e, "TenantWideRead"), Flag(e, "TenantWideManage"), vessels, company == Guid.Empty ? null : company, Text(e, "ActorKind"), Flag(e, "SystemAdministrator")), roles);
    }

    // Same normalization as ActorResolver.TrustedRoleContext (1-16 distinct canonical GUIDs, sorted); anything else is no role.
    internal static string? RoleContext(string?[] refs) => refs is { Length: > 0 and <= 16 } &&
        refs.All(x => x is { Length: 36 } && Guid.TryParseExact(x, "D", out var id) && id != Guid.Empty) &&
        refs.Distinct(StringComparer.OrdinalIgnoreCase).Count() == refs.Length
        ? string.Join(',', refs.Select(x => Guid.Parse(x!).ToString("D")).Order(StringComparer.Ordinal)) : null;

    public static async Task<int> RunAsync(string connection, string tenantCode, TextReader input, TextWriter output)
    {
        if (await IdentityCommand.TenantByCode(connection, tenantCode) is not { } tenant) return IdentityCommand.Fail("Unknown tenant code.");
        Input[] entries;
        try { entries = Parse(await input.ReadToEndAsync()); }
        catch (Exception ex) when (ex is JsonException or FormatException) { return IdentityCommand.Fail("Standard input is not the membership configuration JSON."); }
        var outcomes = new List<Outcome>();
        foreach (var item in entries.Where(x => x.Entry.TenantId == tenant.Id).OrderBy(x => x.Entry.ActorId))
        {
            var e = item.Entry;
            if (e.ActorId == Guid.Empty || e.Issuer is not { Length: > 0 and <= 1024 } || e.Subject is not { Length: > 0 and <= 255 })
            { outcomes.Add(new(e.ActorId, Skipped, InvalidEntry)); continue; }
            // Same rule as the screen's import: an identity or actor listed twice is governed by neither copy here.
            if (entries.Count(x => x.Entry.Issuer == e.Issuer && x.Entry.Subject == e.Subject) != 1 || entries.Count(x => x.Entry.ActorId == e.ActorId) != 1)
            { outcomes.Add(new(e.ActorId, Skipped, Duplicate)); continue; }
            outcomes.Add(await AdoptOneAsync(connection, tenant.Id, item));
        }
        await output.WriteLineAsync(JsonSerializer.Serialize(new
        {
            adopted = outcomes.Where(o => o.Result == Adopted).Select(o => o.ActorId),
            alreadyAdopted = outcomes.Where(o => o.Result == AlreadyAdopted).Select(o => o.ActorId),
            roles = outcomes.Where(o => o.Result is Adopted or AlreadyAdopted).Select(o => new { actorId = o.ActorId, roleIds = o.RoleIds ?? [] }),
            keptInConfiguration = outcomes.Where(o => o.Result is Imported or AlreadyImported).Select(o => new { actorId = o.ActorId, reason = o.Reason }),
            skipped = outcomes.Where(o => o.Result == Skipped).Select(o => new { actorId = o.ActorId, reason = o.Reason })
        }));
        return 0;
    }

    private static async Task<Outcome> AdoptOneAsync(string connection, Guid tenant, Input item)
    {
        var e = item.Entry;
        var plan = ConfiguredMembershipAdoption.Plan(e, tenant);
        await using var db = IdentityCommand.Context(connection, tenant);
        await using var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            var now = db.Clock.GetUtcNow();
            var account = await db.UserAccounts.SingleOrDefaultAsync(a => a.Id == e.ActorId);
            if (account != null && (account.Issuer != e.Issuer || account.Subject != e.Subject)) return new(e.ActorId, Skipped, ActorConflict);
            if (account == null && await db.UserAccounts.AnyAsync(a => a.Issuer == e.Issuer && a.Subject == e.Subject)) return new(e.ActorId, Skipped, ActorConflict);
            var memberships = account == null ? [] : await db.AccountMemberships.Where(m => m.AccountId == e.ActorId).Take(2).ToArrayAsync();
            if (account != null && memberships.Length != 1) return new(e.ActorId, Skipped, ActorConflict);
            var membership = memberships.SingleOrDefault();
            if (account?.Source == "AdminProvisioned")
            {
                // The current grant may have been edited on the screen since: report the role ids of its latest revision.
                var latest = membership!.Source == "AdminProvisioned"
                    ? await db.MembershipGrantRevisions.Where(g => g.MembershipId == membership.Id).OrderByDescending(g => g.Revision).Select(g => g.Bundles).FirstOrDefaultAsync()
                    : null;
                return latest != null ? new(e.ActorId, AlreadyAdopted, null, RoleIds(MembershipGrantPolicy.Split(latest))) : new(e.ActorId, Skipped, ActorConflict);
            }
            if (account != null && account.Source != "ConfigurationImport") return new(e.ActorId, Skipped, ActorConflict);
            if (membership?.Status == "Revoked") return new(e.ActorId, AlreadyImported, Revoked);
            // Unknown company/vessel references narrow the grant; nothing is invented (same rule as the screen's import).
            var company = plan.ActiveCompanyId is { } c && await db.Companies.AnyAsync(x => x.Id == c) ? c : (Guid?)null;
            var configuredVessels = (e.Vessels ?? []).Where(v => v.VesselId != Guid.Empty).Select(v => v.VesselId).Distinct().ToArray();
            var known = await db.Vessels.Where(v => configuredVessels.Contains(v.Id)).Select(v => v.Id).ToArrayAsync();
            if (!plan.Adoptable)
            {
                if (account != null) return new(e.ActorId, AlreadyImported, plan.Skip);
                AddImported(db, tenant, item, company, known, now);
                await db.SaveChangesAsync();
                await transaction.CommitAsync();
                return new(e.ActorId, Imported, plan.Skip);
            }
            var membershipId = AccountMembershipIds.For(tenant, e.ActorId);
            if (account == null)
            {
                // Bound account (subject = account id): the holder already signs in with the operator-issued password.
                db.UserAccounts.Add(new UserAccount { TenantId = tenant, Id = e.ActorId, Issuer = LocalIdentityPolicy.LocalIssuer, Subject = e.Subject,
                    Source = "AdminProvisioned", CreatedAt = now });
                // RoleContext, company and the vessel snapshot keep the configured sessions working unchanged until the operator
                // removes the configuration entry; the database grant below governs from then on.
                db.AccountMemberships.Add(new AccountMembership { TenantId = tenant, Id = membershipId, AccountId = e.ActorId, Status = "Active",
                    StatusReason = "AdminProvisioning", StatusChangedAt = now, AccessRevision = 0, RoleContext = item.RoleContext, ActiveCompanyId = company,
                    Source = "AdminProvisioned", CreatedAt = now });
                foreach (var v in plan.Vessels.Where(v => known.Contains(v.VesselId)))
                    db.AccountMembershipVesselGrants.Add(new AccountMembershipVesselGrant { TenantId = tenant, MembershipId = membershipId, VesselId = v.VesselId, CanEdit = v.CanEdit });
            }
            else
            {
                // The one allowed source change (AccountMembershipStorage.IsAccountAdoption / IsMembershipAdoption): ids,
                // issuer, subject and status stay; the access revision advances so configuration-era sessions end.
                membershipId = membership!.Id;
                account.Source = "AdminProvisioned";
                membership.Source = "AdminProvisioned";
                membership.AccessRevision += 1;
            }
            db.MembershipGrantRevisions.Add(new MembershipGrantRevision { TenantId = tenant, MembershipId = membershipId, Revision = 1,
                Bundles = MembershipGrantPolicy.Canonical(plan.Bundles), IndividualPermissions = MembershipGrantPolicy.Canonical(plan.IndividualPermissions),
                Permissions = MembershipGrantPolicy.Canonical(plan.EffectivePermissions), TenantWideRead = plan.TenantWideRead, TenantWideManage = plan.TenantWideManage,
                ActiveCompanyId = company, GrantedBy = OperatorCli, CreatedAt = now });
            foreach (var v in plan.Vessels.Where(v => known.Contains(v.VesselId)))
                db.MembershipGrantVessels.Add(new MembershipGrantVessel { TenantId = tenant, MembershipId = membershipId, Revision = 1, VesselId = v.VesselId, CanEdit = v.CanEdit });
            // The proof of a person behind the account (HumanMembership): the operator configuration declared ActorKind Human and
            // the operator issued the credential. The invitation's secret is random and never shown, so it can never be used.
            var invitation = new MembershipInvitation { TenantId = tenant, Id = Guid.NewGuid(), MembershipId = membershipId,
                TokenHash = MembershipInvitationPolicy.Hash(MembershipInvitationPolicy.NewSecret()), ExpectedSubject = e.Subject, Status = "Pending",
                CreatedAt = now, ExpiresAt = now + MembershipInvitationPolicy.Lifetime, CreatedBy = OperatorCli };
            db.MembershipInvitations.Add(invitation);
            await db.SaveChangesAsync();
            invitation.Status = "Accepted";
            invitation.ClosedAt = now;
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return new(e.ActorId, Adopted, null, RoleIds(plan.Bundles));
        }
        catch (DbUpdateException ex) when (PostgresFailure.Provider(ex) is { SqlState: "23505" } unique &&
            unique.ConstraintName is "IX_Accounts_IssuerSubject" or "AK_Accounts_Id")
        {
            // The identity is bound in another tenant (invisible through the tenant filter): this entry only.
            await transaction.RollbackAsync();
            return new(e.ActorId, Skipped, BoundElsewhere);
        }
    }

    internal const string OperatorCli = "system:operator-cli";

    // The role context of a database grant (ProvisionedGrant.RoleContext): its bundles' role ids, canonical and sorted.
    internal static string[] RoleIds(IEnumerable<string> bundles) =>
        [.. bundles.Select(MembershipRoleBundles.Find).OfType<RoleBundle>().Select(b => b.RoleId.ToString("D")).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    // The screen's import (MembershipEndpoints.Import): a lifecycle record of a configuration-governed membership, so it is listed.
    private static void AddImported(PoseidonDbContext db, Guid tenant, Input item, Guid? company, Guid[] knownVessels, DateTimeOffset now)
    {
        var e = item.Entry;
        var membership = AccountMembershipIds.For(tenant, e.ActorId);
        db.UserAccounts.Add(new UserAccount { TenantId = tenant, Id = e.ActorId, Issuer = e.Issuer!, Subject = e.Subject, Source = "ConfigurationImport", CreatedAt = now });
        db.AccountMemberships.Add(new AccountMembership { TenantId = tenant, Id = membership, AccountId = e.ActorId, Status = "Active",
            StatusReason = "ConfigurationImport", StatusChangedAt = now, AccessRevision = 0, RoleContext = item.RoleContext, ActiveCompanyId = company,
            Source = "ConfigurationImport", CreatedAt = now });
        foreach (var grant in (e.Vessels ?? []).Where(g => knownVessels.Contains(g.VesselId)).GroupBy(g => g.VesselId))
            db.AccountMembershipVesselGrants.Add(new AccountMembershipVesselGrant { TenantId = tenant, MembershipId = membership, VesselId = grant.Key,
                CanEdit = grant.All(g => g.CanEdit) });
    }
}
