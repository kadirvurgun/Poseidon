using System.Buffers.Text;

namespace Poseidon.Domain;

// NP-07: web push (RFC 8030 transport, RFC 8291 message encryption, RFC 8292 VAPID). A person registers each browser or phone once; the server keeps
// the endpoint and keys protected and sends only "open POSEIDON" and the kind of the news. A push message never names a record, a vessel, a person,
// a date or a decision, and it approves, acknowledges or releases nothing: the person opens the app and the app shows what the person may see.
public static class WebPushPolicy
{
    public const string Channel = DueNoticePolicy.Push;
    // What the message says happened. A due reminder (NP-03) and a new item in the person's own inbox (a task, a returned or decided record).
    public const string DueKind = "DUE_NOTICE", InboxKind = "INBOX";
    public static readonly string[] Kinds = [DueKind, InboxKind];
    // A person may switch push off per reminder source and for inbox items.
    public static string[] MuteCodes => [.. DueNoticePolicy.Sources, InboxKind];
    public const string Active = "ACTIVE", Revoked = "REVOKED";
    public static readonly string[] States = [Active, Revoked];
    // Why a device no longer receives anything: the person (or an administrator of the own account) removed it, the push service says it is gone,
    // or the person registered more devices than allowed and the oldest was replaced.
    public const string ByPerson = "revoked_by_person", Gone = "gone_at_push_service", Replaced = "replaced_by_newer_device";
    public static readonly string[] RevokeReasons = [ByPerson, Gone, Replaced];
    public const int MaxDevicesPerPerson = 10, MaxEndpoint = 2048, MaxLabel = 80, TtlSeconds = 86400;
    // Push services of the browsers in use. The operator may narrow or extend the list; an endpoint elsewhere is refused, so that the server never
    // posts to an address a person typed (SSRF).
    public static readonly string[] DefaultHosts = ["fcm.googleapis.com", "updates.push.services.mozilla.com", "push.services.mozilla.com", "notify.windows.com", "push.apple.com"];

    public static bool ValidEndpoint(string? endpoint, IReadOnlyCollection<string> hosts) =>
        endpoint is { Length: > 0 and <= MaxEndpoint } && !endpoint.Any(char.IsControl) && !endpoint.Any(char.IsWhiteSpace) &&
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0 &&
        uri.HostNameType == UriHostNameType.Dns && AllowedHost(uri.IdnHost, hosts);

    public static bool AllowedHost(string host, IReadOnlyCollection<string> hosts) =>
        hosts.Any(h => h.Length > 0 && (string.Equals(host, h, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase)));

    // p256dh: an uncompressed P-256 point (65 bytes, 0x04 first); auth: 16 random bytes. Both base64url without padding, as the browser gives them.
    public static bool ValidKeys(string? p256dh, string? auth) => Bytes(p256dh) is { Length: 65 } point && point[0] == 4 && Bytes(auth) is { Length: 16 };
    public static byte[]? Bytes(string? value)
    {
        if (value is not { Length: > 0 and <= 128 } || value.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))) return null;
        try { return Base64Url.DecodeFromChars(value); } catch (FormatException) { return null; }
    }

    // The person's own name for the device ("Telefonum"); optional, one line.
    public static bool ValidLabel(string? label) => label == null || label is { Length: > 0 and <= MaxLabel } && label.Trim() == label && !label.Any(char.IsControl);

    public static bool Muted(string kind, string? source, IReadOnlyCollection<string> mutedPush) =>
        kind == InboxKind ? mutedPush.Contains(InboxKind) : source != null && mutedPush.Contains(source);
    public static bool ValidMutes(string[]? codes) => codes != null && codes.Length <= MuteCodes.Length && codes.All(c => MuteCodes.Contains(c, StringComparer.Ordinal)) &&
        codes.Distinct(StringComparer.Ordinal).Count() == codes.Length;

    // The whole plaintext of a push message. Nothing personal and nothing about safety: the version and the kind.
    public static string Payload(string kind) => Kinds.Contains(kind, StringComparer.Ordinal) ? $"{{\"v\":1,\"kind\":\"{kind}\"}}" : throw new ArgumentOutOfRangeException(nameof(kind));
}

// NP-07 mobile approval inbox. It lists the person's own open workflow tasks and in-app notices; each action is the module's own command with all of its
// server rules (second person, separation of duties, version). A master's RELEASE and a tug master's GO are decisions of the appointed person on the
// module's own screen: they are no workflow task, so the inbox can never offer them, and NeverOffered keeps it so if a subject of that name appears.
public static class MobileInboxPolicy
{
    public static readonly string[] NeverOffered = ["RELEASE", "GO", "MASTER_RELEASE", "TUG_GO", "TUG_RELEASE", "VOYAGE_RELEASE"];
    public static bool Offers(string subjectType) => WorkflowCatalog.Definable(subjectType) != null && !NeverOffered.Any(n => subjectType.Contains(n, StringComparison.Ordinal) && IsWord(subjectType, n));
    private static bool IsWord(string subject, string word) => subject == word || subject.StartsWith(word + "_", StringComparison.Ordinal) || subject.EndsWith("_" + word, StringComparison.Ordinal) || subject.Contains("_" + word + "_", StringComparison.Ordinal);
}
