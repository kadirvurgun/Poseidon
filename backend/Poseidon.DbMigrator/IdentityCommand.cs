using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Security;

// IDENTITY-LOCAL-01 WP-B: operator bootstrap of the built-in identity provider (first administrator password, tenants,
// tenancy mode). Runs on the server with the database secret; every write is a tenant-scoped, audited SaveChanges
// attributed to system:operator-cli. The password is read from POSEIDON_BOOTSTRAP_PASSWORD or standard input, never from
// a process argument, and is never printed. set-password creates no account, membership or grant: the account id must be an
// existing database account or an operator membership (Authentication:Oidc:Memberships, Issuer urn:poseidon:local,
// Subject = account id). adopt-configured (IDENTITY-ADOPT, IdentityAdoptCommand) turns such operator memberships into
// database-managed ones that the administration screen edits.
internal static class IdentityCommand
{
    public const string Flag = "identity";
    public const string Usage =
        "Usage: identity set-password <tenant-code> <account-id> <login-email> [--must-change]\n" +
        "       identity create-tenant <tenant-code> <name>\n" +
        "       identity platform <SingleTenant|MultiTenant> <default-tenant-code>\n" +
        "       identity adopt-configured <tenant-code>   (configuration JSON on standard input)";

    private static ActorContext Operator() => new("system:operator-cli", "System", Guid.NewGuid().ToString(), Source: "OperatorCli");

    internal static PoseidonDbContext Context(string connection, Guid tenant) =>
        new(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, tenant, Operator());

    // The tenant lookup by code is an operator action on the server, not a request input.
    internal static async Task<Tenant?> TenantByCode(string connection, string code)
    {
        await using var locator = new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, Guid.Empty, Operator());
        return await locator.Tenants.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(t => t.Code == code);
    }

    public static async Task<int> RunAsync(string connection, string[] args)
    {
        if (args.Length < 2) return Fail(Usage);
        return args[1] switch
        {
            "set-password" when args.Length is 5 or 6 && (args.Length == 5 || args[5] == "--must-change") =>
                await SetPasswordAsync(connection, args[2], args[3], args[4], args.Length == 6),
            "create-tenant" when args.Length == 4 => await CreateTenantAsync(connection, args[2], args[3]),
            "platform" when args.Length == 4 => await PlatformAsync(connection, args[2], args[3]),
            IdentityAdoptCommand.Verb when args.Length == 3 => await IdentityAdoptCommand.RunAsync(connection, args[2], Console.In, Console.Out),
            _ => Fail(Usage)
        };
    }

    internal static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 2;
    }

    internal static string? ReadPassword(Func<string?> environment, TextReader input)
    {
        var value = environment();
        if (string.IsNullOrEmpty(value)) value = input.ReadLine();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static async Task<int> SetPasswordAsync(string connection, string tenantCode, string accountText, string email, bool mustChange)
    {
        if (!Guid.TryParse(accountText, out var account) || account == Guid.Empty) return Fail("Invalid account id.");
        if (!LocalIdentityPolicy.IsValidLogin(email)) return Fail("Invalid login e-mail.");
        if (await TenantByCode(connection, tenantCode) is not { } tenant) return Fail("Unknown tenant code.");
        var secretInput = ReadPassword(() => Environment.GetEnvironmentVariable("POSEIDON_BOOTSTRAP_PASSWORD"), Console.In);
        if (secretInput == null) return Fail("Provide the password in POSEIDON_BOOTSTRAP_PASSWORD or on standard input.");
        await using var db = Context(connection, tenant.Id);
        var policy = (await db.IdentityPolicyRevisions.AsNoTracking().Where(r => r.State == "Approved").OrderByDescending(r => r.Revision).FirstOrDefaultAsync())
            ?.ToSettings() ?? LocalIdentityPolicy.Defaults;
        var login = LocalIdentityPolicy.NormalizeLogin(email);
        var errors = LocalIdentityPolicy.ValidatePassword(secretInput, policy, login);
        if (errors.Length > 0) return Fail("Password refused by the identity policy: " + string.Join(", ", errors));
        await using (var locator = new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, Guid.Empty, Operator()))
            if (await locator.LocalCredentials.IgnoreQueryFilters().AnyAsync(c => c.LoginName == login && c.AccountId != account) ||
                await locator.LocalCredentials.IgnoreQueryFilters().AnyAsync(c => c.AccountId == account && c.TenantId != tenant.Id))
                return Fail("The login or account is already used elsewhere.");
        var now = db.Clock.GetUtcNow();
        var hash = new PasswordHashing().Hash(secretInput, policy.PasswordMinLength);
        var credential = await db.LocalCredentials.SingleOrDefaultAsync(c => c.AccountId == account);
        if (credential == null)
        {
            credential = new LocalCredential { TenantId = tenant.Id, AccountId = account, LoginName = login, Email = email.Trim(), Status = "Active",
                CreatedBy = "system:operator-cli", CreatedAt = now };
            db.LocalCredentials.Add(credential);
        }
        else if (credential.LoginName != login) return Fail("The account already has a different login; use the administration screen.");
        // Operator-asserted: the operator typed the address for a known person, so it counts as verified.
        credential.EmailVerifiedAt ??= now;
        credential.PasswordHash = hash;
        credential.PasswordChangedAt = now;
        credential.MustChangePassword = mustChange;
        credential.FailedAttempts = 0;
        credential.LockoutEndsAt = null;
        credential.Status = "Active";
        db.PasswordHistory.Add(new PasswordHistoryEntry { TenantId = tenant.Id, AccountId = account, Id = Guid.NewGuid(), PasswordHash = hash, CreatedAt = now });
        // Every open session of the account ends with the old password.
        foreach (var session in await db.UserSessions.Where(s => s.AccountId == account && s.RevokedAt == null).ToArrayAsync())
        { session.RevokedAt = now; session.RevokedBy = "system:operator-cli"; session.RevocationReason = "PasswordChanged"; }
        await db.SaveChangesAsync();
        Console.WriteLine("Password set for the account" + (mustChange ? "; it must be changed at the next sign-in." : "."));
        return 0;
    }

    internal static bool ValidTenantCode(string code) =>
        code.Length is >= 2 and <= 32 && code.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-') && code[0] != '-' && code[^1] != '-';

    private static async Task<int> CreateTenantAsync(string connection, string code, string name)
    {
        code = code.Trim().ToLowerInvariant();
        name = name.Trim();
        if (!ValidTenantCode(code)) return Fail("Tenant code: 2-32 characters a-z, 0-9 and '-'.");
        if (name.Length is 0 or > 200 || name.Any(char.IsControl)) return Fail("Tenant name: 1-200 characters.");
        await using (var locator = new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, Guid.Empty, Operator()))
        {
            if (await locator.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Code == code)) return Fail("Tenant code already exists.");
            var platform = await locator.PlatformSettings.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync();
            if (platform?.TenancyMode == LocalIdentityStorage.SingleTenant && await locator.Tenants.IgnoreQueryFilters().AnyAsync())
                return Fail("The installation is SingleTenant; a second tenant is refused.");
        }
        var id = Guid.NewGuid();
        await using var db = Context(connection, id);
        db.Tenants.Add(new Tenant { Id = id, Code = code, Name = name });
        await db.SaveChangesAsync();
        Console.WriteLine($"Tenant created: {id:D}");
        return 0;
    }

    private static async Task<int> PlatformAsync(string connection, string mode, string defaultCode)
    {
        if (!LocalIdentityStorage.TenancyModes.Contains(mode)) return Fail("Mode must be SingleTenant or MultiTenant.");
        if (await TenantByCode(connection, defaultCode) is not { } tenant) return Fail("Unknown tenant code.");
        PlatformSetting? existing;
        await using (var locator = new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, Guid.Empty, Operator()))
        {
            if (mode == LocalIdentityStorage.SingleTenant && await locator.Tenants.IgnoreQueryFilters().CountAsync() != 1)
                return Fail("SingleTenant requires exactly one tenant.");
            existing = await locator.PlatformSettings.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync();
        }
        // The row is owned by the tenant it was created in (the platform operator tenant); only its values change.
        await using var db = Context(connection, existing?.TenantId ?? tenant.Id);
        var now = db.Clock.GetUtcNow();
        var row = await db.PlatformSettings.SingleOrDefaultAsync();
        if (row == null)
            db.PlatformSettings.Add(new PlatformSetting { TenantId = tenant.Id, TenancyMode = mode, DefaultTenantId = tenant.Id, UpdatedBy = "system:operator-cli", UpdatedAt = now });
        else
        {
            row.TenancyMode = mode; row.DefaultTenantId = tenant.Id; row.UpdatedBy = "system:operator-cli"; row.UpdatedAt = now;
        }
        await db.SaveChangesAsync();
        Console.WriteLine($"Platform tenancy: {mode}, default tenant {SafeCode(defaultCode)}.");
        return 0;
    }

    private static string SafeCode(string code) => new(code.Where(c => !char.IsControl(c)).Take(32).ToArray());
}
