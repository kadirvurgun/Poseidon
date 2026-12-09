using Microsoft.AspNetCore.Identity;

namespace Poseidon.Security;

// Reuses the versioned, salted Identity format (PBKDF2, IdentityV3). Never implement a password digest with SHA/MD5.
// IDENTITY-LOCAL-01: the minimum length comes from the tenant identity policy (8-64, default 12); the policy validator
// (LocalIdentityPolicy.ValidatePassword) runs first, this guard only refuses values no policy can allow.
public sealed class PasswordHashing
{
    public const int AbsoluteMinimumLength = 8;
    public const int AbsoluteMaximumLength = 256;
    public const int DefaultMinimumLength = 12;

    private readonly PasswordHasher<object> hasher = new();
    private readonly object subject = new();
    // A fixed hash of a random value: verifying against it costs the same as a real verification, so an unknown login
    // and a wrong password take the same time.
    private static readonly Lazy<string> Dummy = new(() => new PasswordHasher<object>().HashPassword(new object(), Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")));

    public string Hash(string password) => Hash(password, DefaultMinimumLength);

    public string Hash(string password, int minimumLength)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        var minimum = Math.Clamp(minimumLength, AbsoluteMinimumLength, 64);
        if (password.Length < minimum || password.Length > AbsoluteMaximumLength)
            throw new ArgumentException($"Password length must be between {minimum} and {AbsoluteMaximumLength} characters.", nameof(password));
        return hasher.HashPassword(subject, password);
    }

    public PasswordVerificationResult Verify(string hash, string password) =>
        hasher.VerifyHashedPassword(subject, hash, password);

    // Same work as Verify for a login that has no password; the result is always Failed.
    public PasswordVerificationResult VerifyDummy(string? password)
    {
        hasher.VerifyHashedPassword(subject, Dummy.Value, password ?? "");
        return PasswordVerificationResult.Failed;
    }
}
