using System.Buffers.Binary;
using System.Buffers.Text;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-07 operator settings. Without a public key and a private key reference web push is NOT_CONFIGURED: nobody can register a device, and every
// push message is recorded as NOT_CONFIGURED, never as sent. The private key is a secret: the setting names an environment variable that holds it
// (OperatorSecretReferences), so it is never in the repository, a configuration file or a log.
public sealed class WebPushSettings
{
    public string? PublicKey { get; set; }
    public string? PrivateKeyReference { get; set; }
    // Contact of the operator for the push services (RFC 8292): mailto: or https:.
    public string? Subject { get; set; }
    public string[]? AllowedHosts { get; set; }
    public int PollSeconds { get; set; } = 30;
    public int SendTimeoutSeconds { get; set; } = 10;
}

// The VAPID key pair after validation. A half or broken configuration stops the start: a wrong key would only look like working push.
public sealed class WebPushVapid
{
    private readonly ECParameters? key;
    public bool Configured => key != null;
    public string? PublicKey { get; }
    public string? Subject { get; }
    public IReadOnlyList<string> Hosts { get; }
    public int PollSeconds { get; }
    public int SendTimeoutSeconds { get; }

    private WebPushVapid(ECParameters? key, string? publicKey, string? subject, IReadOnlyList<string> hosts, int poll, int timeout) =>
        (this.key, PublicKey, Subject, Hosts, PollSeconds, SendTimeoutSeconds) = (key, publicKey, subject, hosts, poll, timeout);

    public static WebPushVapid NotConfigured { get; } = new(null, null, null, WebPushPolicy.DefaultHosts, 300, 10);

    public static WebPushVapid From(WebPushSettings s, Func<string, string?> read)
    {
        var hosts = s.AllowedHosts is { Length: > 0 } h ? h : WebPushPolicy.DefaultHosts;
        if (hosts.Length > 32 || hosts.Any(x => x is not { Length: > 2 and <= 253 } || x.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-')) || x.StartsWith('.')))
            throw new InvalidOperationException("WebPush:AllowedHosts is invalid.");
        if (s.PollSeconds is < 5 or > 3600 || s.SendTimeoutSeconds is < 1 or > 60) throw new InvalidOperationException("WebPush timing is outside its bounds.");
        if (s.PublicKey == null && s.PrivateKeyReference == null && s.Subject == null) return new(null, null, null, hosts, 300, s.SendTimeoutSeconds);
        if (s.PublicKey == null || s.PrivateKeyReference == null || s.Subject == null) throw new InvalidOperationException("WebPush needs PublicKey, PrivateKeyReference and Subject together.");
        if (!(s.Subject.StartsWith("mailto:", StringComparison.Ordinal) && s.Subject.Length is > 8 and <= 200 || Uri.TryCreate(s.Subject, UriKind.Absolute, out var subject) && subject.Scheme == Uri.UriSchemeHttps) || s.Subject.Any(char.IsControl))
            throw new InvalidOperationException("WebPush:Subject must be a mailto: or https: contact.");
        // Never echo the secret or the reference in an exception.
        var secret = OperatorSecretReferences.Resolve(s.PrivateKeyReference, read) ?? throw new InvalidOperationException("WebPush private key is unavailable.");
        var parameters = Parse(s.PublicKey, secret) ?? throw new InvalidOperationException("WebPush keys do not form a P-256 key pair.");
        return new(parameters, s.PublicKey, s.Subject, hosts, s.PollSeconds, s.SendTimeoutSeconds);
    }

    // Public key: uncompressed point, base64url. Private key: the 32-byte scalar, base64url. The pair must sign and verify together.
    internal static ECParameters? Parse(string publicKey, string privateKey)
    {
        if (WebPushPolicy.Bytes(publicKey) is not { Length: 65 } q || q[0] != 4 || WebPushPolicy.Bytes(privateKey.Trim()) is not { Length: 32 } d) return null;
        var parameters = new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = d, Q = new() { X = q[1..33], Y = q[33..] } };
        try
        {
            using var signer = ECDsa.Create(parameters);
            using var verifier = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = parameters.Q });
            var probe = RandomNumberGenerator.GetBytes(32);
            return verifier.VerifyData(probe, signer.SignData(probe, HashAlgorithmName.SHA256), HashAlgorithmName.SHA256) ? parameters : null;
        }
        catch (CryptographicException) { return null; }
    }

    // RFC 8292: a JWT for the origin of the push service, valid for 12 hours at most.
    internal string Token(Uri endpoint, DateTimeOffset now)
    {
        if (key is not { } k) throw new InvalidOperationException("WebPush is not configured.");
        using var signer = ECDsa.Create(k);
        var header = Base64Url.EncodeToString("{\"typ\":\"JWT\",\"alg\":\"ES256\"}"u8);
        var claims = Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object> { ["aud"] = endpoint.GetLeftPart(UriPartial.Authority), ["exp"] = now.AddHours(12).ToUnixTimeSeconds(), ["sub"] = Subject! }));
        var unsigned = header + "." + claims;
        return unsigned + "." + Base64Url.EncodeToString(signer.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256));
    }
}

// RFC 8291 message encryption (aes128gcm, one record). The browser's keys decrypt it; the push service sees ciphertext only.
public static class WebPushCrypto
{
    public static byte[] Encrypt(ReadOnlySpan<byte> plaintext, byte[] p256dh, byte[] auth, ECDiffieHellman? sender = null, byte[]? salt = null)
    {
        if (p256dh is not { Length: 65 } || p256dh[0] != 4 || auth is not { Length: 16 } || plaintext.Length > 3000) throw new ArgumentException("Invalid push subscription keys or payload.");
        using var own = sender == null ? ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256) : null;
        var server = sender ?? own!;
        using var receiver = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = p256dh[1..33], Y = p256dh[33..] } });
        var q = server.ExportParameters(false).Q; byte[] serverPublic = [4, .. q.X!, .. q.Y!];
        var shared = server.DeriveRawSecretAgreement(receiver.PublicKey);
        salt ??= RandomNumberGenerator.GetBytes(16);
        byte[] keyInfo = [.. "WebPush: info\0"u8, .. p256dh, .. serverPublic];
        var ikm = HKDF.Expand(HashAlgorithmName.SHA256, HKDF.Extract(HashAlgorithmName.SHA256, shared, auth), 32, keyInfo);
        var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt);
        var cek = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, "Content-Encoding: aes128gcm\0"u8.ToArray());
        var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, "Content-Encoding: nonce\0"u8.ToArray());
        byte[] padded = [.. plaintext, 2];
        var cipher = new byte[padded.Length]; var tag = new byte[16];
        using (var gcm = new AesGcm(cek, 16)) gcm.Encrypt(nonce, padded, cipher, tag);
        var body = new byte[16 + 4 + 1 + 65 + cipher.Length + 16];
        salt.CopyTo(body, 0); BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(16), 4096); body[20] = 65; serverPublic.CopyTo(body, 21);
        cipher.CopyTo(body, 86); tag.CopyTo(body, 86 + cipher.Length);
        return body;
    }
}

public sealed record PushTarget(string Endpoint, string P256dh, string Auth) { public override string ToString() => nameof(PushTarget); }
public enum PushSendResult { Accepted, Gone, Rejected, Transient }

// One HTTP post to one push service. Endpoint, keys and the response body are never logged.
public sealed class WebPushSender(IHttpClientFactory clients, WebPushVapid vapid, TimeProvider time, ILogger<WebPushSender> logger)
{
    public const string HttpName = "WebPush";
    public async Task<PushSendResult> SendAsync(PushTarget target, string kind, CancellationToken ct)
    {
        if (!vapid.Configured || !WebPushPolicy.ValidEndpoint(target.Endpoint, vapid.Hosts) || WebPushPolicy.Bytes(target.P256dh) is not { } p256dh || WebPushPolicy.Bytes(target.Auth) is not { } auth ||
            !WebPushPolicy.ValidKeys(target.P256dh, target.Auth)) return PushSendResult.Rejected;
        var endpoint = new Uri(target.Endpoint);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new ByteArrayContent(WebPushCrypto.Encrypt(Encoding.UTF8.GetBytes(WebPushPolicy.Payload(kind)), p256dh, auth)) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream"); request.Content.Headers.ContentEncoding.Add("aes128gcm");
        request.Headers.TryAddWithoutValidation("TTL", WebPushPolicy.TtlSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        request.Headers.TryAddWithoutValidation("Urgency", "normal");
        request.Headers.TryAddWithoutValidation("Authorization", $"vapid t={vapid.Token(endpoint, time.GetUtcNow())}, k={vapid.PublicKey}");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct); deadline.CancelAfter(TimeSpan.FromSeconds(vapid.SendTimeoutSeconds));
        try
        {
            using var response = await clients.CreateClient(HttpName).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            return response.StatusCode switch
            {
                HttpStatusCode.Created or HttpStatusCode.Accepted or HttpStatusCode.OK => PushSendResult.Accepted,
                HttpStatusCode.NotFound or HttpStatusCode.Gone => PushSendResult.Gone,
                HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError => PushSendResult.Transient,
                _ => PushSendResult.Rejected
            };
        }
        catch (Exception e) when (!ct.IsCancellationRequested && e is HttpRequestException or OperationCanceledException)
        {
            logger.LogWarning("Push service unreachable ({ExceptionType}).", e.GetType().Name);
            return PushSendResult.Transient;
        }
    }

    internal static void Register(IServiceCollection services) =>
        services.AddHttpClient(HttpName, c => c.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = true, ConnectTimeout = TimeSpan.FromSeconds(10) });
}

// Endpoint and keys of a device, bound to tenant and row: a copied ciphertext does not decrypt. A lost key ring makes the device unusable, never readable.
public sealed class PushSubscriptionProtection(IDataProtectionProvider provider)
{
    private IDataProtector For(Guid tenant, Guid id) => provider.CreateProtector("Poseidon.PushSubscription.v1", tenant.ToString("N"), id.ToString("N"));
    public string Protect(Guid tenant, Guid id, PushTarget target) => For(tenant, id).Protect(JsonSerializer.Serialize(target));
    public PushTarget? Unprotect(Guid tenant, Guid id, string? value)
    {
        if (value == null) return null;
        try { return JsonSerializer.Deserialize<PushTarget>(For(tenant, id).Unprotect(value)) is { Endpoint.Length: > 0, P256dh.Length: > 0, Auth.Length: > 0 } t ? t : null; }
        catch (Exception e) when (e is CryptographicException or JsonException or FormatException) { return null; }
    }
}

// The devices of one person. Sending revokes a device that the push service calls gone and notes the last accepted message, in the audited
// SaveChanges of the context the caller gives (its actor is on the trail).
public sealed class WebPushDevices(WebPushVapid vapid, WebPushSender sender, PushSubscriptionProtection protection, TimeProvider time)
{
    public bool Configured => vapid.Configured;
    public static Task<bool> AnyAsync(PoseidonDbContext db, Guid person, CancellationToken ct) =>
        db.PushSubscriptions.AsNoTracking().AnyAsync(s => s.ActorId == person && s.State == WebPushPolicy.Active, ct);
    internal static void Revoke(PushSubscription s, string by, string reason, DateTimeOffset now)
    { s.State = WebPushPolicy.Revoked; s.ProtectedSubscription = null; s.RevokedAt = now; s.RevokedBy = by; s.RevokeReason = reason; s.Revision++; }

    public async Task<InvitationSendOutcome> SendAsync(PoseidonDbContext db, Guid person, string kind, string actor, CancellationToken ct)
    {
        if (!Configured) return InvitationSendOutcome.NotConfigured;
        var devices = await db.PushSubscriptions.Where(s => s.ActorId == person && s.State == WebPushPolicy.Active).OrderBy(s => s.CreatedAt).ThenBy(s => s.Id).Take(WebPushPolicy.MaxDevicesPerPerson).ToListAsync(ct);
        bool accepted = false, transient = false;
        foreach (var device in devices)
        {
            var result = protection.Unprotect(db.TenantId, device.Id, device.ProtectedSubscription) is { } target ? await sender.SendAsync(target, kind, ct) : PushSendResult.Rejected;
            if (result == PushSendResult.Accepted) { accepted = true; device.LastSentAt = time.GetUtcNow(); }
            else if (result == PushSendResult.Gone) Revoke(device, actor, WebPushPolicy.Gone, time.GetUtcNow());
            else if (result == PushSendResult.Transient) transient = true;
        }
        if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(ct);
        return accepted ? InvitationSendOutcome.Accepted : transient ? InvitationSendOutcome.TransientFailure : InvitationSendOutcome.PermanentFailure;
    }
}

// NP-03 seam: due reminders through web push. The address names tenant and person only; the devices are read when the message leaves.
public sealed class WebPushNoticeChannel(DueNoticeDatabase database, WebPushDevices devices) : INoticeChannel
{
    public string Code => DueNoticePolicy.Push;
    public bool Configured => devices.Configured;
    public async Task<string?> AddressAsync(PoseidonDbContext db, Guid recipient, CancellationToken ct) =>
        await WebPushDevices.AnyAsync(db, recipient, ct) ? $"{db.TenantId:N}:{recipient:N}" : null;
    public async Task<InvitationSendOutcome> SendAsync(NoticeMessage message, CancellationToken ct)
    {
        var parts = message.Address.Split(':');
        if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "N", out var tenant) || !Guid.TryParseExact(parts[1], "N", out var person)) return InvitationSendOutcome.PermanentFailure;
        await using var db = database.Open(tenant, NoticeDeliveryDispatcher.ActorId);
        return db == null ? InvitationSendOutcome.TransientFailure : await devices.SendAsync(db, person, WebPushPolicy.DueKind, NoticeDeliveryDispatcher.ActorId, ct);
    }
}

// The rest of the inbox: a new task, a returned or decided record. One push per new unread notice of a person who has a device that existed when the
// notice was written; due reminders are left to their own PUSH channel. It decides nothing about a record and tells nothing about it.
public sealed class PushInboxDispatcher(DueNoticeDatabase database, WebPushDevices devices, WebPushVapid vapid, TimeProvider time, ILogger<PushInboxDispatcher> logger) : BackgroundService
{
    public const string ActorId = "system:push-delivery";
    private const int Batch = 100;
    private static readonly TimeSpan Window = TimeSpan.FromDays(1);
    private readonly SemaphoreSlim gate = new(1, 1);

    internal async Task<int> RunOnceAsync(CancellationToken ct)
    {
        if (!await gate.WaitAsync(0, ct)) return 0;
        try
        {
            Guid[] tenants; var now = time.GetUtcNow();
            await using (var scan = database.Open(Guid.Empty, ActorId))
            {
                if (scan == null) return 0;
                tenants = await scan.PushSubscriptions.IgnoreQueryFilters().AsNoTracking().Where(s => s.State == WebPushPolicy.Active).Select(s => s.TenantId)
                    .Union(scan.PushDeliveries.IgnoreQueryFilters().AsNoTracking().Where(d => d.State == NoticeDeliveryPolicy.Queued).Select(d => d.TenantId)).Distinct().OrderBy(t => t).Take(256).ToArrayAsync(ct);
            }
            var finished = 0;
            foreach (var tenant in tenants)
            {
                try { finished += await RunTenantAsync(tenant, ct); }
                catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { logger.LogWarning("Push deliveries of one tenant could not be processed ({ExceptionType}).", e.GetType().Name); }
            }
            return finished;
        }
        finally { gate.Release(); }
    }

    internal async Task<int> RunTenantAsync(Guid tenant, CancellationToken ct)
    {
        await using var db = database.Open(tenant, ActorId); if (db == null) return 0;
        var now = time.GetUtcNow(); var since = now - Window;
        var fresh = await db.InboxNotices.AsNoTracking().Where(n => n.CreatedAt >= since && n.ReadAt == null && !DueNoticePolicy.Topics.Contains(n.Topic) &&
                db.PushSubscriptions.Any(s => s.ActorId == n.RecipientId && s.State == WebPushPolicy.Active && s.CreatedAt <= n.CreatedAt) && !db.PushDeliveries.Any(d => d.NoticeId == n.Id))
            .OrderBy(n => n.CreatedAt).ThenBy(n => n.Id).Select(n => new { n.Id, n.RecipientId }).Take(Batch).ToArrayAsync(ct);
        if (fresh.Length > 0)
        {
            var people = fresh.Select(n => n.RecipientId).Distinct().ToArray();
            var muted = await db.NoticeChannelPreferences.AsNoTracking().Where(p => people.Contains(p.ActorId)).ToDictionaryAsync(p => p.ActorId, p => p.MutedPush, ct);
            foreach (var n in fresh)
            {
                var row = new PushDelivery { TenantId = tenant, Id = Guid.NewGuid(), NoticeId = n.Id, RecipientId = n.RecipientId, Kind = WebPushPolicy.InboxKind, CreatedAt = now };
                if (WebPushPolicy.Muted(WebPushPolicy.InboxKind, null, muted.GetValueOrDefault(n.RecipientId) ?? [])) End(row, NoticeDeliveryPolicy.Cancelled, NoticeDeliveryPolicy.MutedByPerson, now);
                else if (!vapid.Configured) End(row, NoticeDeliveryPolicy.NotConfigured, InvitationDeliveryPolicy.ErrorNotConfigured, now);
                else row.NextAttemptAt = now;
                db.PushDeliveries.Add(row);
            }
            try { await db.SaveChangesAsync(ct); }
            // Another instance wrote the same notices first.
            catch (Exception e) when (PostgresFailure.IsWriteConflict(e)) { db.ChangeTracker.Clear(); }
        }
        var due = await db.PushDeliveries.AsNoTracking().Where(d => d.State == NoticeDeliveryPolicy.Queued && d.NextAttemptAt <= now).OrderBy(d => d.NextAttemptAt).ThenBy(d => d.Id).Select(d => d.Id).Take(Batch).ToArrayAsync(ct);
        var finished = 0;
        foreach (var id in due)
        {
            try { if (await DeliverAsync(db, id, ct)) finished++; }
            catch (Exception e) when (DueNoticeDatabase.Isolated(e, ct)) { db.ChangeTracker.Clear(); logger.LogWarning("Push delivery {DeliveryId} could not be processed ({ExceptionType}).", id, e.GetType().Name); }
        }
        return finished;
    }

    private static void End(PushDelivery row, string state, string? code, DateTimeOffset now) { row.State = state; row.LastErrorCode = code; row.NextAttemptAt = null; row.CompletedAt = now; }

    private async Task<bool> DeliverAsync(PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        db.ChangeTracker.Clear(); var now = time.GetUtcNow();
        var row = await db.PushDeliveries.SingleOrDefaultAsync(d => d.Id == id, ct);
        if (row == null || row.State != NoticeDeliveryPolicy.Queued || row.NextAttemptAt > now) return false;
        var notice = await db.InboxNotices.AsNoTracking().SingleAsync(n => n.Id == row.NoticeId, ct);
        var muted = await db.NoticeChannelPreferences.AsNoTracking().Where(p => p.ActorId == row.RecipientId).Select(p => p.MutedPush).SingleOrDefaultAsync(ct) ?? [];
        string? stop = notice.ReadAt != null ? NoticeDeliveryPolicy.AlreadyTold : WebPushPolicy.Muted(row.Kind, null, muted) ? NoticeDeliveryPolicy.MutedByPerson :
            !await WebPushDevices.AnyAsync(db, row.RecipientId, ct) ? NoticeDeliveryPolicy.AddressUnavailable : null;
        if (!vapid.Configured) End(row, NoticeDeliveryPolicy.NotConfigured, InvitationDeliveryPolicy.ErrorNotConfigured, now);
        else if (stop != null) End(row, NoticeDeliveryPolicy.Cancelled, stop, now);
        else if (row.Attempts >= InvitationDeliveryPolicy.MaxAttempts) End(row, NoticeDeliveryPolicy.Failed, InvitationDeliveryPolicy.ErrorExhausted, now);
        else
        {
            // The attempt is counted before the message leaves: a second instance that read the same row loses the version race and sends nothing.
            row.Attempts++; row.NextAttemptAt = now + TimeSpan.FromMinutes(5);
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return false; }
            var outcome = await devices.SendAsync(db, row.RecipientId, row.Kind, ActorId, ct);
            var step = InvitationDeliveryPolicy.After(row.Attempts, outcome, time.GetUtcNow());
            row.State = InvitationDeliveryPolicy.Wire(step.State); row.LastErrorCode = step.ErrorCode;
            if (row.State == NoticeDeliveryPolicy.Queued) row.NextAttemptAt = step.NextAttemptAt; else { row.NextAttemptAt = null; row.CompletedAt = time.GetUtcNow(); }
        }
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return false; }
        logger.LogInformation("Push delivery {DeliveryId} is {State} ({Code}).", row.Id, row.State, row.LastErrorCode ?? "-");
        return row.State != NoticeDeliveryPolicy.Queued;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(vapid.Configured ? vapid.PollSeconds : 300), time, stoppingToken); await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("Push delivery is unavailable ({ExceptionType}).", e.GetType().Name); }
        }
    }
}
