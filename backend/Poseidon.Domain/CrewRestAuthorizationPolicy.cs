namespace Poseidon.Domain;

// REST-BACKEND-20261224 (NP-04 open item): MLC 2006 Standard A2.3 paragraph 12 lets the record of hours of rest be endorsed by "the master, or a
// person authorized by the master". The authorization is a recorded act of the currently appointed Master of the vessel (server-provisioned
// SafeManningDecision Master appointment): a named person on board, a reason and a time window; revocable; audited. A second person is not
// required, but the master can never authorize themself. A signature given under it names both the delegate and the granting appointment. Nothing
// here appoints anybody to a position or decides that a record is compliant; it only lets the delegate sign on behalf of the master.
public static class CrewRestAuthorizationPolicy
{
    public const int ReasonMin = 5, ReasonMax = 1000;
    // At most half a year per authorization; a longer need is granted again.
    public const int MaximumDays = 184;
    // A window may start a little before the server clock (the master's device clock may lag); never more.
    public static readonly TimeSpan BackdateTolerance = TimeSpan.FromMinutes(10);
    public const string Active = "ACTIVE", Revoked = "REVOKED", Expired = "EXPIRED", Scheduled = "SCHEDULED";
    public static readonly string[] States = [Active, Revoked];
    public const string SelfAuthorization = "self_authorization", WindowInvalid = "validation_failed", AlreadyRevoked = "invalid_transition";

    private static bool Text(string? value, int min, int max) => value is { } v && v.Trim().Length >= min && v.Trim().Length <= max &&
        !v.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'));

    /// <summary>Null when the grant is complete and in range; otherwise the closed refusal code. The grantor and the delegate are HR persons.</summary>
    public static string? GrantRefusal(Guid grantorPerson, Guid delegatePerson, DateTimeOffset validFrom, DateTimeOffset validTo, string? reason, DateTimeOffset now)
    {
        if (grantorPerson == Guid.Empty || delegatePerson == Guid.Empty) return WindowInvalid;
        if (grantorPerson == delegatePerson) return SelfAuthorization;
        if (!Text(reason, ReasonMin, ReasonMax)) return WindowInvalid;
        if (validTo <= validFrom || validTo - validFrom > TimeSpan.FromDays(MaximumDays) || validFrom < now - BackdateTolerance || validTo <= now) return WindowInvalid;
        return null;
    }

    public static bool ValidRevokeReason(string? reason) => Text(reason, ReasonMin, ReasonMax);

    /// <summary>Whether a delegate may sign on behalf of the master at this moment: inside the window and not revoked before it.</summary>
    public static bool Current(DateTimeOffset validFrom, DateTimeOffset validTo, DateTimeOffset? revokedAt, DateTimeOffset at) =>
        validFrom <= at && at < validTo && (revokedAt == null || revokedAt > at);

    /// <summary>What a reader sees: REVOKED, EXPIRED, SCHEDULED (not started yet) or ACTIVE.</summary>
    public static string StateAt(DateTimeOffset validFrom, DateTimeOffset validTo, DateTimeOffset? revokedAt, DateTimeOffset at) =>
        revokedAt != null && revokedAt <= at ? Revoked : at >= validTo ? Expired : at < validFrom ? Scheduled : Active;
}
