using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-C: tenant identity provider administration (identity.provider.manage; tenant from the trusted actor)
// and administrator unlinking. Administrators can never link an external identity to someone else's account (that would let
// an administrator sign in as the user through an IdP they control); only the identity holder links, from the account page.

public sealed record IdentityProviderDto(Guid Id, string Kind, string Code, string DisplayName, bool Enabled, string? Authority, string? ClientId,
    bool SecretSet, string? Scopes, string? AllowedDomains, string? LdapHost, int? LdapPort, bool LdapUseSsl, string? LdapBaseDn, string? LdapBindDn,
    string? LdapUserFilter, string? LdapEmailAttribute, int LinkCount, string? CallbackUrl, uint Version);
public sealed record IdentityProviderTestDto(string Result);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record IdentityProviderCommand(string? Kind, string? Code, string? DisplayName, bool? Enabled, string? Authority, string? DirectoryTenant,
    string? ClientId, string? ClientSecret, bool? ClearSecret, string? Scopes, string? AllowedDomains, string? LdapHost, int? LdapPort, bool? LdapUseSsl,
    string? LdapBaseDn, string? LdapBindDn, string? LdapBindPassword, string? LdapUserFilter, string? LdapEmailAttribute);

// Normalized, validated provider settings (secret in plain text only between validation and protection).
public sealed record IdentityProviderValues(string Kind, string Code, string DisplayName, bool Enabled, string? Authority, string? ClientId, string? Scopes,
    string? AllowedDomains, string? LdapHost, int? LdapPort, bool LdapUseSsl, string? LdapBaseDn, string? LdapBindDn, string? LdapUserFilter,
    string? LdapEmailAttribute, string? NewSecret, bool ClearSecret);

public static class IdentityProviderRules
{
    // Field names of the provider secret in validation answers (kept as constants: no secret-looking literal pair in source).
    private const string LdapSecretField = "ldapBindPassword", OidcSecretField = "clientSecret";
    // existing: null on create. Kind and code are immutable after creation (links depend on the provider's subject namespace).
    public static (IdentityProviderValues? Values, Dictionary<string, string[]> Errors) Validate(IdentityProviderCommand c, IdentityProvider? existing)
    {
        var errors = new Dictionary<string, string[]>();
        void Error(string field, string code) => errors[field] = [code];
        var kind = c.Kind ?? existing?.Kind;
        if (kind == null || !LocalIdentityPolicy.ProviderKinds.Contains(kind, StringComparer.Ordinal)) Error("kind", "provider_kind_unknown");
        else if (existing != null && kind != existing.Kind) Error("kind", "immutable_field");
        var code = c.Code?.Trim().ToUpperInvariant() ?? existing?.Code;
        if (!LocalIdentityPolicy.IsCatalogCode(code)) Error("code", "invalid_code");
        else if (existing != null && code != existing.Code) Error("code", "immutable_field");
        var name = c.DisplayName?.Trim();
        if (name is not { Length: >= 1 and <= 80 } || name.Any(char.IsControl)) Error("displayName", "required");
        var domains = ExternalIdentityProtocol.NormalizeDomains(c.AllowedDomains, out var domainsValid);
        if (!domainsValid) Error("allowedDomains", "invalid_domain");
        var secret = string.IsNullOrEmpty(c.ClientSecret) ? null : c.ClientSecret;
        if (secret is { Length: > 1024 } || secret?.Any(char.IsControl) == true) Error("clientSecret", "invalid_secret");
        string? authority = null, clientId = null, scopes = null, host = null, baseDn = null, bindDn = null, filter = null, emailAttribute = null;
        int? port = null;
        var useSsl = c.LdapUseSsl ?? true;
        if (kind == LocalIdentityPolicy.ProviderLdap)
        {
            if (c.Authority != null || c.ClientId != null || c.ClientSecret != null || c.Scopes != null || c.DirectoryTenant != null) Error("kind", "fields_not_applicable");
            host = c.LdapHost?.Trim().ToLowerInvariant();
            if (!ExternalIdentityProtocol.ValidLdapHost(host)) Error("ldapHost", "invalid_host");
            port = c.LdapPort ?? (useSsl ? 636 : 389);
            if (port is < 1 or > 65535) Error("ldapPort", "invalid_port");
            baseDn = c.LdapBaseDn?.Trim();
            if (!ExternalIdentityProtocol.ValidDistinguishedName(baseDn)) Error("ldapBaseDn", "invalid_dn");
            bindDn = string.IsNullOrWhiteSpace(c.LdapBindDn) ? null : c.LdapBindDn.Trim();
            if (bindDn != null && !ExternalIdentityProtocol.ValidDistinguishedName(bindDn)) Error("ldapBindDn", "invalid_dn");
            filter = string.IsNullOrWhiteSpace(c.LdapUserFilter) ? ExternalIdentityProtocol.DefaultLdapFilter : c.LdapUserFilter.Trim();
            if (!ExternalIdentityProtocol.ValidLdapFilterTemplate(filter)) Error("ldapUserFilter", "invalid_filter");
            emailAttribute = string.IsNullOrWhiteSpace(c.LdapEmailAttribute) ? ExternalIdentityProtocol.DefaultLdapEmailAttribute : c.LdapEmailAttribute.Trim();
            if (!ExternalIdentityProtocol.ValidAttribute(emailAttribute)) Error("ldapEmailAttribute", "invalid_attribute");
            secret = string.IsNullOrEmpty(c.LdapBindPassword) ? null : c.LdapBindPassword;
            if (secret is { Length: > 1024 } || secret?.Any(char.IsControl) == true) Error("ldapBindPassword", "invalid_secret");
            // A bind DN needs its password (stored or supplied); an anonymous search has neither.
            var willHaveSecret = secret != null || existing?.ProtectedSecret != null && c.ClearSecret != true;
            if (bindDn != null && !willHaveSecret) Error("ldapBindPassword", "required");
        }
        else if (kind != null && errors.GetValueOrDefault("kind") == null)
        {
            if (c.LdapHost != null || c.LdapBaseDn != null || c.LdapBindDn != null || c.LdapBindPassword != null || c.LdapUserFilter != null || c.LdapPort != null)
                Error("kind", "fields_not_applicable");
            if (c.DirectoryTenant != null && (kind != LocalIdentityPolicy.ProviderMicrosoft || !ExternalIdentityProtocol.ValidMicrosoftDirectory(c.DirectoryTenant.Trim().ToLowerInvariant())))
                Error("directoryTenant", "invalid_directory");
            authority = ExternalIdentityProtocol.NormalizeAuthority(c.Authority ?? LocalIdentityPolicy.DefaultAuthority(kind, c.DirectoryTenant?.Trim().ToLowerInvariant()));
            if (authority == null) Error("authority", c.Authority == null ? "required" : "https_required");
            clientId = c.ClientId?.Trim();
            if (clientId is not { Length: >= 1 and <= 256 } || clientId.Any(char.IsControl)) Error("clientId", "required");
            scopes = ExternalIdentityProtocol.NormalizeScopes(c.Scopes, out var scopesValid);
            if (!scopesValid) Error("scopes", "openid_required");
            if (c.LdapEmailAttribute != null) Error("kind", "fields_not_applicable");
        }
        // SEC-HARDENING-20261225: the stored client secret / LDAP bind password is only ever sent to the endpoint it was entered
        // for. Moving the provider to another authority, host, port or transport keeps it only if it is entered again, so an
        // administrator cannot redirect a secret they never saw to a server of their choosing (credential pass-back).
        if (errors.Count == 0 && existing?.ProtectedSecret != null && secret == null && c.ClearSecret != true && MovesSecretEndpoint(existing, authority, host, port, useSsl))
            Error(kind == LocalIdentityPolicy.ProviderLdap ? LdapSecretField : OidcSecretField, "required");
        if (errors.Count > 0) return (null, errors);
        return (new IdentityProviderValues(kind!, code!, name!, c.Enabled ?? existing?.Enabled ?? false, authority, clientId, scopes, domains, host, port, useSsl,
            baseDn, bindDn, filter, emailAttribute, secret, c.ClearSecret == true && secret == null), errors);
    }

    public static bool MovesSecretEndpoint(IdentityProvider existing, string? authority, string? host, int? port, bool useSsl) =>
        existing.Kind == LocalIdentityPolicy.ProviderLdap
            ? !string.Equals(existing.LdapHost, host, StringComparison.Ordinal) || existing.LdapPort != port || existing.LdapUseSsl != useSsl
            : !string.Equals(existing.Authority, authority, StringComparison.Ordinal);

    // Fields that define the provider's subject namespace. Changing them while links exist could map a subject issued by a
    // different directory/issuer onto an existing account, so it is refused (unlink first).
    public static bool ChangesSubjectNamespace(IdentityProvider existing, IdentityProviderValues v) =>
        !string.Equals(existing.Authority, v.Authority, StringComparison.Ordinal) ||
        !string.Equals(existing.LdapHost, v.LdapHost, StringComparison.Ordinal) || existing.LdapPort != v.LdapPort ||
        !string.Equals(existing.LdapBaseDn, v.LdapBaseDn, StringComparison.Ordinal);

    public static void Apply(IdentityProvider target, IdentityProviderValues v, IdentitySecrets secrets, string actor, DateTimeOffset now)
    {
        target.DisplayName = v.DisplayName; target.Enabled = v.Enabled; target.Authority = v.Authority; target.ClientId = v.ClientId; target.Scopes = v.Scopes;
        target.AllowedDomains = v.AllowedDomains; target.LdapHost = v.LdapHost; target.LdapPort = v.LdapPort; target.LdapUseSsl = v.LdapUseSsl;
        target.LdapBaseDn = v.LdapBaseDn; target.LdapBindDn = v.LdapBindDn; target.LdapUserFilter = v.LdapUserFilter; target.LdapEmailAttribute = v.LdapEmailAttribute;
        if (v.NewSecret != null) target.ProtectedSecret = secrets.ProtectProviderSecret(v.NewSecret);
        else if (v.ClearSecret) target.ProtectedSecret = null;
        target.UpdatedBy = actor; target.UpdatedAt = now;
    }
}

public static class ExternalIdentityAdministrationEndpoints
{
    private const string Permission = "identity.provider.manage";
    private const string Action = "IdentityProviderAdministration";

    internal static bool CanManageProviders(TrustedActor a) => a.HasWriteAttribution && a.TenantWideManage && a.Permissions.Contains(Permission);
    // Administrative unlink of a user's identity: account administrators or provider administrators.
    internal static bool CanUnlinkForOthers(TrustedActor a) => a.HasWriteAttribution && a.TenantWideManage &&
        (a.Permissions.Contains("identity.account.manage") || a.Permissions.Contains(Permission));

    public static void MapExternalIdentityAdministration(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/identity").RequireAuthorization();
        g.MapGet("/providers", List).WithName("ListIdentityProviders")
            .WithSummary("Identity providers of the caller's tenant (identity.provider.manage). Secrets are never returned; secretSet tells whether one is stored.")
            .Produces<IdentityProviderDto[]>().Produces(401).ProducesProblem(403).Produces(503);
        g.MapPost("/providers", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Create(h)).WithName("CreateIdentityProvider")
            .WithSummary("Creates a Google, Microsoft (Entra ID), generic OIDC or LDAP provider. Authority defaults per kind (Microsoft: directoryTenant or common); an https authority is required. clientSecret / ldapBindPassword are write-only and stored protected. A new code is unique in the tenant (409 code_already_used).")
            .Accepts<IdentityProviderCommand>("application/json").Produces<IdentityProviderDto>(201).ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(409).Produces(503);
        g.MapPut("/providers/{id:guid}", (Guid id, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken, [FromHeader(Name = "If-Match")] string? ifMatch) => Update(h, id))
            .WithName("UpdateIdentityProvider")
            .WithSummary("Replaces a provider's settings (If-Match: \"<version>\"; stale ⇒ 409 version_conflict, missing ⇒ 428 version_required). Kind and code are immutable; the authority / LDAP directory cannot change while identities are linked (409 resource_in_use). An omitted secret keeps the stored one; clearSecret removes it.")
            .Accepts<IdentityProviderCommand>("application/json").Produces<IdentityProviderDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(428).Produces(503);
        IdentityCommands.RouteCommand(app.MapDelete("/api/v1/identity/providers/{id:guid}", Delete).Accepts<DefinitionDeleteCommand>("application/json").Produces<DeletedRecordDto>(), "DeleteIdentityProvider",
            "Deletes a provider no account is linked to, with its stored secret (identity.provider.manage, expectedVersion); with links: 409 resource_in_use, disable it instead.");
        g.MapPost("/providers/{id:guid}/test", (Guid id, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Test(h, id)).WithName("TestIdentityProvider")
            .WithSummary("Connectivity test: OIDC discovery (ok | discovery_failed | issuer_mismatch | signing_keys_missing | secret_unreadable) or LDAP connect and service bind (ok | connect_failed | bind_failed | secret_unreadable).")
            .Produces<IdentityProviderTestDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        g.MapGet("/accounts/{accountId:guid}/external-logins", AccountLinks).WithName("ListAccountExternalLogins")
            .WithSummary("External identities linked to one account of the tenant (identity.account.manage or identity.provider.manage). Subjects are never returned.")
            .Produces<ExternalLoginDto[]>().Produces(401).ProducesProblem(403).Produces(503);
        g.MapPost("/accounts/{accountId:guid}/external-logins/{linkId:guid}/unlink", (Guid accountId, Guid linkId, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) =>
            AdminUnlink(h, accountId, linkId)).WithName("UnlinkAccountExternalLogin")
            .WithSummary("Administrator removes a user's external link (e.g. a lost or compromised external account) and ends the sessions opened through it. Administrators cannot add links.")
            .Produces(204).Produces(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(503);
    }

    private static async Task<(TrustedActor? Actor, IResult? Failure)> Authorize(HttpContext h, Func<TrustedActor, bool> allowed, bool command, Guid? resource)
    {
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var actor = h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);
        if (actor == null || !allowed(actor)) { await audit.WriteAsync(h, Action, "permission_denied", resourceId: resource); return (null, ExternalIdentityEndpoints.Problem(h, 403, "permission_denied")); }
        if (command && ExternalIdentityEndpoints.Impersonating(h)) { await audit.WriteAsync(h, Action, "impersonation_read_only", resourceId: resource); return (null, ExternalIdentityEndpoints.Problem(h, 403, "impersonation_read_only")); }
        if (command && !await ExternalIdentityEndpoints.CsrfValid(h)) { await audit.WriteAsync(h, Action, "csrf_invalid", resourceId: resource); return (null, ExternalIdentityEndpoints.Problem(h, 403, "csrf_invalid")); }
        return (actor, null);
    }

    private static async Task<IdentityProviderDto[]> Dtos(HttpContext h, PoseidonDbContext db, Guid? only)
    {
        var callback = ExternalIdentityProtocol.CallbackUri(h.RequestServices.GetRequiredService<ExternalIdentitySettings>().PublicBaseUrl);
        var rows = await db.IdentityProviders.AsNoTracking().Where(p => only == null || p.Id == only).OrderBy(p => p.Code).Take(100).ToArrayAsync(h.RequestAborted);
        var ids = rows.Select(r => r.Id).ToArray();
        var counts = await db.ExternalLogins.AsNoTracking().Where(l => ids.Contains(l.ProviderId)).GroupBy(l => l.ProviderId)
            .Select(x => new { x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, h.RequestAborted);
        return [.. rows.Select(p => new IdentityProviderDto(p.Id, p.Kind, p.Code, p.DisplayName, p.Enabled, p.Authority, p.ClientId, p.ProtectedSecret != null,
            p.Scopes, p.AllowedDomains, p.LdapHost, p.LdapPort, p.LdapUseSsl, p.LdapBaseDn, p.LdapBindDn, p.LdapUserFilter, p.LdapEmailAttribute,
            counts.GetValueOrDefault(p.Id), p.Kind == LocalIdentityPolicy.ProviderLdap ? null : callback, p.Version))];
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        var (actor, failure) = await Authorize(h, CanManageProviders, false, null);
        if (actor == null) return failure!;
        var rows = await Dtos(h, db, null);
        await audit.WriteAsync(h, Action, "Success");
        return Results.Ok(rows);
    }

    private static async Task<IResult> Create(HttpContext h)
    {
        var (actor, failure) = await Authorize(h, CanManageProviders, true, null);
        if (actor == null) return failure!;
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var command = await ExternalIdentityEndpoints.ReadBody<IdentityProviderCommand>(h, 8192);
        if (command == null) { await audit.WriteAsync(h, Action, "invalid_request"); return ExternalIdentityEndpoints.Problem(h, 400, "invalid_request"); }
        var (values, errors) = IdentityProviderRules.Validate(command, null);
        if (values == null) { await audit.WriteAsync(h, Action, "validation_failed"); return ExternalIdentityEndpoints.Problem(h, 400, "validation_failed", errors); }
        var db = h.RequestServices.GetRequiredService<PoseidonDbContext>();
        if (await db.IdentityProviders.AnyAsync(p => p.Code == values.Code, h.RequestAborted))
        { await audit.WriteAsync(h, Action, "code_already_used"); return ExternalIdentityEndpoints.Problem(h, 409, "code_already_used"); }
        var now = h.UtcNow();
        var provider = new IdentityProvider
        {
            TenantId = actor.TenantId, Id = Guid.NewGuid(), Kind = values.Kind, Code = values.Code, DisplayName = values.DisplayName,
            CreatedBy = actor.Id.ToString("D"), CreatedAt = now, UpdatedBy = actor.Id.ToString("D"), UpdatedAt = now
        };
        IdentityProviderRules.Apply(provider, values, h.RequestServices.GetRequiredService<IdentitySecrets>(), actor.Id.ToString("D"), now);
        db.IdentityProviders.Add(provider);
        try { await db.SaveChangesAsync(h.RequestAborted); }
        catch (DbUpdateException ex) when (PostgresFailure.IsConflict(ex))
        { db.ChangeTracker.Clear(); await audit.WriteAsync(h, Action, "code_already_used"); return ExternalIdentityEndpoints.Problem(h, 409, "code_already_used"); }
        await audit.WriteAsync(h, Action, "Success", resourceId: provider.Id);
        var dto = (await Dtos(h, db, provider.Id)).Single();
        h.Response.Headers.ETag = $"\"{dto.Version}\"";
        return Results.Created($"/api/v1/identity/providers/{provider.Id:D}", dto);
    }

    private static async Task<IResult> Update(HttpContext h, Guid id)
    {
        var (actor, failure) = await Authorize(h, CanManageProviders, true, id);
        if (actor == null) return failure!;
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var ifMatch = h.Request.Headers.IfMatch.ToString().Trim();
        if (!(ifMatch.Length > 2 && ifMatch[0] == '"' && ifMatch[^1] == '"' && uint.TryParse(ifMatch[1..^1], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var expected)))
        { await audit.WriteAsync(h, Action, "invalid_request", resourceId: id); return ExternalIdentityEndpoints.Problem(h, 428, "version_required"); }
        var command = await ExternalIdentityEndpoints.ReadBody<IdentityProviderCommand>(h, 8192);
        if (command == null) { await audit.WriteAsync(h, Action, "invalid_request", resourceId: id); return ExternalIdentityEndpoints.Problem(h, 400, "invalid_request"); }
        var db = h.RequestServices.GetRequiredService<PoseidonDbContext>();
        var provider = await db.IdentityProviders.SingleOrDefaultAsync(p => p.Id == id, h.RequestAborted);
        if (provider == null) { await audit.WriteAsync(h, Action, "resource_not_found", resourceId: id); return ExternalIdentityEndpoints.Problem(h, 404, "resource_not_found"); }
        if (provider.Version != expected) { await audit.WriteAsync(h, Action, "version_conflict", resourceId: id); return ExternalIdentityEndpoints.Problem(h, 409, "version_conflict"); }
        var (values, errors) = IdentityProviderRules.Validate(command, provider);
        if (values == null) { await audit.WriteAsync(h, Action, "validation_failed", resourceId: id); return ExternalIdentityEndpoints.Problem(h, 400, "validation_failed", errors); }
        if (IdentityProviderRules.ChangesSubjectNamespace(provider, values) && await db.ExternalLogins.AnyAsync(l => l.ProviderId == id, h.RequestAborted))
        { await audit.WriteAsync(h, Action, "resource_in_use", resourceId: id); return ExternalIdentityEndpoints.Problem(h, 409, "resource_in_use"); }
        IdentityProviderRules.Apply(provider, values, h.RequestServices.GetRequiredService<IdentitySecrets>(), actor.Id.ToString("D"), h.UtcNow());
        db.Entry(provider).Property(p => p.Version).OriginalValue = expected;
        try { await db.SaveChangesAsync(h.RequestAborted); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); await audit.WriteAsync(h, Action, "version_conflict", resourceId: id); return ExternalIdentityEndpoints.Problem(h, 409, "version_conflict"); }
        await audit.WriteAsync(h, Action, "Success", resourceId: id);
        var dto = (await Dtos(h, db, id)).Single();
        h.Response.Headers.ETag = $"\"{dto.Version}\"";
        return Results.Ok(dto);
    }

    // DEF-GRID-20261215: an unused row is really deleted; a used one answers 409 resource_in_use and is disabled instead.
    private static Task<IResult> Delete(Guid id, HttpContext h) =>
        IdentityCommands.RunAsync<DefinitionDeleteCommand>(h, Action, "IdentityProviderDelete", CanManageProviders, id, null, async (ctx, c) =>
        {
            if (c.ExpectedVersion == null) return IdentityCommands.Outcome.Invalid(new() { ["expectedVersion"] = ["required"] });
            var row = await ctx.Db.IdentityProviders.SingleOrDefaultAsync(x => x.Id == id, ctx.Ct);
            if (row == null) return IdentityCommands.Outcome.Refuse(404, "resource_not_found");
            if (!IdentityCommands.Expect(ctx.Db, row, c.ExpectedVersion)) return IdentityCommands.Outcome.Refuse(409, "version_conflict");
            if (await ctx.Db.ExternalLogins.AnyAsync(l => l.ProviderId == id, ctx.Ct)) return IdentityCommands.Outcome.Refuse(409, "resource_in_use");
            ctx.Db.IdentityProviders.Remove(row);
            return IdentityCommands.Outcome.Done(id);
        }, IdentityCommands.Deleted);

    private static async Task<IResult> Test(HttpContext h, Guid id)
    {
        var (actor, failure) = await Authorize(h, CanManageProviders, true, id);
        if (actor == null) return failure!;
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var db = h.RequestServices.GetRequiredService<PoseidonDbContext>();
        var p = await db.IdentityProviders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, h.RequestAborted);
        if (p == null) { await audit.WriteAsync(h, Action, "resource_not_found", resourceId: id); return ExternalIdentityEndpoints.Problem(h, 404, "resource_not_found"); }
        var secret = h.RequestServices.GetRequiredService<IdentitySecrets>().UnprotectProviderSecret(p.ProtectedSecret);
        string result;
        if (p.ProtectedSecret != null && secret == null) result = "secret_unreadable";
        else if (p.Kind == LocalIdentityPolicy.ProviderLdap)
            result = await h.RequestServices.GetRequiredService<ILdapDirectory>().TestAsync(LdapProviderSettingsFactory.From(p, secret), h.RequestAborted);
        else result = await h.RequestServices.GetRequiredService<ExternalOidcClient>().TestAsync(p.Kind, p.Authority!, h.RequestAborted);
        await audit.WriteAsync(h, Action, result == "ok" ? "Success" : "provider_unavailable", resourceId: id);
        return Results.Ok(new IdentityProviderTestDto(result));
    }

    private static async Task<IResult> AccountLinks(Guid accountId, HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        var (actor, failure) = await Authorize(h, CanUnlinkForOthers, false, accountId);
        if (actor == null) return failure!;
        var rows = await ExternalIdentityEndpoints.LinksOf(db, accountId, h.RequestAborted);
        await audit.WriteAsync(h, Action, "Success", resourceId: accountId);
        return Results.Ok(rows);
    }

    private static async Task<IResult> AdminUnlink(HttpContext h, Guid accountId, Guid linkId)
    {
        var (actor, failure) = await Authorize(h, CanUnlinkForOthers, true, linkId);
        if (actor == null) return failure!;
        // A security takedown may leave the account without sign-in method; it is recovered by password reset or invitation.
        var (status, code) = await ExternalIdentityEndpoints.RemoveLink(h, accountId, linkId, actor.Id, requireRemainingMethod: false);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, Action, code, resourceId: linkId);
        return status == 204 ? Results.NoContent() : ExternalIdentityEndpoints.Problem(h, status, code);
    }
}
