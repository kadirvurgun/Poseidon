using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-D. Account management (52.02 Rev3 §7): the signed-in person edits display name, language, time zone and
// profile picture; position, job title and company are organisational labels set by an identity administrator and never grant
// a permission. Avatar (IDN-09): PNG/JPEG/WebP by magic bytes only, at most 512 KB, served nosniff with a no-content CSP, to the
// holder or a tenant reader. The login address is shown masked only; it is never logged or audited.
public sealed record ProfileRefDto(Guid Id, string Name);
public sealed record AccountProfileDto(Guid AccountId, string? DisplayName, string? Language, string? TimeZone, bool HasAvatar, string? AvatarUrl,
    ProfileRefDto? Position, ProfileRefDto? JobTitle, ProfileRefDto? Company, string? LoginEmailMasked, string[] Languages, uint? Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record AccountProfileCommand(long? ExpectedVersion, string? DisplayName, string? Language, string? TimeZone);

public static class AccountProfileEndpoints
{
    private const string AuditAction = "AccountProfile";

    public static void MapAccountProfile(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/account/profile", Read).RequireAuthorization("DirectoryRead").WithName("GetAccountProfile")
            .WithSummary("The caller's own profile: display name, language, time zone, avatar flag/url, position, job title, company and the masked sign-in e-mail.")
            .Produces<AccountProfileDto>().Produces(401).ProducesProblem(403).Produces(503);
        IdentityCommands.RouteCommand(app.MapPut("/api/v1/account/profile", Save), "AccountProfileSave",
            "Saves the caller's own display name (<=120), language (closed list) and time zone (IANA/Windows id). Antiforgery required; expectedVersion is required once a profile exists (stale => 409 version_conflict). Position, title and company are not editable here.");
        IdentityCommands.RouteCommand(app.MapPut("/api/v1/account/avatar", SaveAvatar).WithFileRateLimit(FileTransferKind.Upload), "AccountAvatarSave",
            "Replaces the caller's profile picture: raw image body or multipart/form-data with one file, at most 512 KB; the type is taken from the magic bytes only (PNG, JPEG, WebP), anything else is 400 file_type_or_size_invalid. Antiforgery required.");
        IdentityCommands.RouteCommand(app.MapDelete("/api/v1/account/avatar", DeleteAvatar), "AccountAvatarDelete",
            "Removes the caller's profile picture. Antiforgery required; repeating it is a no-op.");
        app.MapGet("/api/v1/account/avatar", (HttpContext h, PoseidonDbContext db, SecurityAudit audit) => Avatar(h, db, audit, null))
            .RequireAuthorization("DirectoryRead").WithName("GetAccountAvatar")
            .WithSummary("The caller's own profile picture (nosniff, Content-Security-Policy default-src 'none', private cache 5 minutes).")
            .Produces(200, contentType: "image/png").Produces(401).ProducesProblem(404).Produces(503);
        app.MapGet("/api/v1/identity/accounts/{accountId:guid}/avatar", (Guid accountId, HttpContext h, PoseidonDbContext db, SecurityAudit audit) => Avatar(h, db, audit, accountId))
            .RequireAuthorization("DirectoryRead").WithName("GetIdentityAccountAvatar")
            .WithSummary("Profile picture of an account of the caller's tenant (identity.account.read or membership.read, tenant-wide).")
            .Produces(200, contentType: "image/png").Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
    }

    internal static async Task<AccountProfileDto> View(PoseidonDbContext db, Guid accountId, bool includeLogin, CancellationToken ct)
    {
        var profile = await db.AccountProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.AccountId == accountId, ct);
        ProfileRefDto? position = null, title = null, company = null;
        if (profile?.PositionId is { } positionId)
            position = await db.HrPositionDefinitions.AsNoTracking().Where(p => p.Id == positionId).Select(p => new ProfileRefDto(p.Id, p.Title)).SingleOrDefaultAsync(ct);
        if (profile?.JobTitleId is { } titleId)
            title = await db.JobTitles.AsNoTracking().Where(t => t.Id == titleId).Select(t => new ProfileRefDto(t.Id, t.Name)).SingleOrDefaultAsync(ct);
        if (profile?.CompanyId is { } companyId)
            company = await db.Companies.AsNoTracking().Where(c => c.Id == companyId).Select(c => new ProfileRefDto(c.Id, c.Name)).SingleOrDefaultAsync(ct);
        string? masked = null;
        if (includeLogin)
            masked = AccountProfilePolicy.MaskEmail(await db.LocalCredentials.AsNoTracking().Where(c => c.AccountId == accountId).Select(c => c.Email).SingleOrDefaultAsync(ct));
        var hasAvatar = profile?.AvatarUpdatedAt != null && profile.AvatarContentType != null;
        var url = hasAvatar ? (includeLogin ? "/api/v1/account/avatar" : $"/api/v1/identity/accounts/{accountId:D}/avatar") + "?v=" + profile!.AvatarUpdatedAt!.Value.ToUnixTimeSeconds() : null;
        return new(accountId, profile?.DisplayName, profile?.Language, profile?.TimeZone, hasAvatar, url, position, title, company, masked,
            LocalIdentityPolicy.Languages, profile?.Version);
    }

    private static async Task<IResult> Read(HttpContext h, PoseidonDbContext db, SecurityAudit audit)
    {
        var actor = IdentityCommands.Actor(h)!;
        var view = await View(db, actor.Id, includeLogin: true, h.RequestAborted);
        await audit.WriteAsync(h, AuditAction, "Success");
        return Results.Ok(view);
    }

    // Self-service writes: the caller edits only the own row (tenant + account from the trusted actor, never from input).
    private static async Task<(TrustedActor? Actor, IResult? Failure)> Begin(HttpContext h)
    {
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var actor = IdentityCommands.Actor(h);
        if (actor == null) return (null, await IdentityCommands.Fail(h, AuditAction, 403, "permission_denied"));
        await audit.WriteAsync(h, AuditAction, "Attempted", resourceId: actor.Id);
        // Audited web writes need a trusted role context (PoseidonDbContext); an actor without one cannot write.
        if (!actor.HasWriteAttribution) return (null, await IdentityCommands.Fail(h, AuditAction, 403, "permission_denied", actor.Id));
        if (!await IdentityCommands.CsrfValid(h)) return (null, await IdentityCommands.Fail(h, AuditAction, 403, "csrf_invalid", actor.Id));
        return (actor, null);
    }

    private static AccountProfile NewProfile(TrustedActor actor, DateTimeOffset now) =>
        new() { TenantId = actor.TenantId, AccountId = actor.Id, UpdatedBy = actor.Id.ToString("D"), UpdatedAt = now };

    private static async Task<IResult> Commit(HttpContext h, PoseidonDbContext db, TrustedActor actor)
    {
        try { await db.SaveChangesAsync(h.RequestAborted); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return await IdentityCommands.Fail(h, AuditAction, 409, "version_conflict", actor.Id); }
        catch (DbUpdateException error) when (PostgresFailure.IsConflict(error)) { db.ChangeTracker.Clear(); return await IdentityCommands.Fail(h, AuditAction, 409, "version_conflict", actor.Id); }
        return Results.Ok(await View(db, actor.Id, includeLogin: true, h.RequestAborted));
    }

    private static async Task<IResult> Save(HttpContext h, PoseidonDbContext db, TimeProvider clock)
    {
        var (actor, failure) = await Begin(h);
        if (actor == null) return failure!;
        if (await IdentityCommands.ReadJson<AccountProfileCommand>(h, 4096) is not { } command)
            return await IdentityCommands.Fail(h, AuditAction, 400, "invalid_request", actor.Id);
        var errors = AccountProfilePolicy.ValidatePreferences(command.DisplayName, command.Language, command.TimeZone);
        if (errors.Count > 0) return await IdentityCommands.Fail(h, AuditAction, 400, "validation_failed", actor.Id, errors);
        var now = clock.GetUtcNow();
        var profile = await db.AccountProfiles.SingleOrDefaultAsync(p => p.AccountId == actor.Id, h.RequestAborted);
        if (profile == null) { profile = NewProfile(actor, now); db.AccountProfiles.Add(profile); }
        else if (!IdentityCommands.Expect(db, profile, command.ExpectedVersion))
            return await IdentityCommands.Fail(h, AuditAction, 409, "version_conflict", actor.Id);
        profile.DisplayName = command.DisplayName; profile.Language = command.Language; profile.TimeZone = command.TimeZone;
        profile.UpdatedBy = actor.Id.ToString("D"); profile.UpdatedAt = now;
        return await Commit(h, db, actor);
    }

    // Reads at most AvatarMaxBytes + 1 bytes from the raw body or the single multipart file.
    private static async Task<byte[]?> ReadImage(HttpContext h)
    {
        if (h.Request.ContentLength > LocalIdentityPolicy.AvatarMaxBytes + 4096) return null;
        Stream source;
        if (h.Request.HasFormContentType)
        {
            var form = await h.Request.ReadFormAsync(h.RequestAborted);
            if (form.Files.Count != 1 || form.Files[0].Length > LocalIdentityPolicy.AvatarMaxBytes) return null;
            source = form.Files[0].OpenReadStream();
        }
        else source = h.Request.Body;
        await using (source)
        {
            using var buffer = new MemoryStream();
            try { await SecureFilePolicy.CopyAsync(source, buffer, LocalIdentityPolicy.AvatarMaxBytes, h.RequestAborted); }
            catch (InvalidDataException) { return null; }
            return buffer.ToArray();
        }
    }

    private static async Task<IResult> SaveAvatar(HttpContext h, PoseidonDbContext db, TimeProvider clock)
    {
        var (actor, failure) = await Begin(h);
        if (actor == null) return failure!;
        byte[]? image;
        try { image = h.Request.Query.Count == 0 ? await ReadImage(h) : null; }
        catch (Exception error) when (error is InvalidDataException or BadHttpRequestException or IOException) { image = null; }
        if (image == null || LocalIdentityPolicy.AvatarContentType(image) is not { } contentType || (image = SafeAvatar(image, contentType)) == null)
            return await IdentityCommands.Fail(h, AuditAction, 400, "file_type_or_size_invalid", actor.Id);
        var now = clock.GetUtcNow();
        var profile = await db.AccountProfiles.SingleOrDefaultAsync(p => p.AccountId == actor.Id, h.RequestAborted);
        if (profile == null) { profile = NewProfile(actor, now); db.AccountProfiles.Add(profile); }
        profile.Avatar = image; profile.AvatarContentType = contentType; profile.AvatarUpdatedAt = now;
        profile.UpdatedBy = actor.Id.ToString("D"); profile.UpdatedAt = now;
        return await Commit(h, db, actor);
    }

    // SEC-HARDEN-FILES (F07-02): the picture is shown to colleagues. A JPEG keeps no EXIF/XMP/IPTC metadata (location, device serial) and,
    // like a PNG, declares at most MaxAvatarPixels (a small file can declare a decompression bomb for every browser that draws it).
    internal const long MaxAvatarPixels = 4096L * 4096;
    internal static byte[]? SafeAvatar(byte[] image, string contentType) => contentType switch
    {
        "image/jpeg" => DocumentBinaryPolicy.StripJpegMetadata(image) is { } clean && DocumentBinaryPolicy.ReadJpeg(clean, MaxAvatarPixels) is { Location: false } ? clean : null,
        // A header that cannot be read cannot be decoded either; a readable one bounds the pixels.
        "image/png" => TenantLogoPolicy.Read(image) is { } png && (long)png.Width * png.Height > MaxAvatarPixels ? null : image,
        _ => image
    };

    private static async Task<IResult> DeleteAvatar(HttpContext h, PoseidonDbContext db, TimeProvider clock)
    {
        var (actor, failure) = await Begin(h);
        if (actor == null) return failure!;
        var profile = await db.AccountProfiles.SingleOrDefaultAsync(p => p.AccountId == actor.Id, h.RequestAborted);
        if (profile?.Avatar == null) return Results.Ok(await View(db, actor.Id, includeLogin: true, h.RequestAborted));
        var now = clock.GetUtcNow();
        profile.Avatar = null; profile.AvatarContentType = null; profile.AvatarUpdatedAt = null;
        profile.UpdatedBy = actor.Id.ToString("D"); profile.UpdatedAt = now;
        return await Commit(h, db, actor);
    }

    private static async Task<IResult> Avatar(HttpContext h, PoseidonDbContext db, SecurityAudit audit, Guid? accountId)
    {
        var actor = IdentityCommands.Actor(h)!;
        var target = accountId ?? actor.Id;
        if (accountId != null && accountId != actor.Id && !IdentityCommands.Reads(actor, "identity.account.read", "membership.read", "identity.account.manage"))
        { await audit.WriteAsync(h, AuditAction, "permission_denied", resourceId: accountId); return IdentityCommands.Problem(h, 403, "permission_denied"); }
        // Tenant isolation: the scoped context only sees the caller's tenant.
        var row = await db.AccountProfiles.AsNoTracking().Where(p => p.AccountId == target && p.Avatar != null)
            .Select(p => new { p.Avatar, p.AvatarContentType }).SingleOrDefaultAsync(h.RequestAborted);
        if (row?.Avatar == null || row.AvatarContentType == null || LocalIdentityPolicy.AvatarContentType(row.Avatar) != row.AvatarContentType)
        { await audit.WriteAsync(h, AuditAction, "resource_not_found", resourceId: target); return IdentityCommands.Problem(h, 404, "resource_not_found"); }
        await audit.WriteAsync(h, AuditAction, "Success", resourceId: target);
        h.Response.Headers.XContentTypeOptions = "nosniff";
        h.Response.Headers.ContentSecurityPolicy = "default-src 'none'";
        h.Response.Headers.CacheControl = "no-store"; // Every read is no-store (endpoint profile NATIVE-READ-1).
        return Results.Bytes(row.Avatar, row.AvatarContentType);
    }
}
