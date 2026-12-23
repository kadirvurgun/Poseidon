using System.Buffers.Binary;
using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-07, database free: RFC 8291 encryption that the receiving browser can open, an RFC 8292 token that the push service can verify, a VAPID
// configuration that is all or nothing, and a sender that never posts outside the allowed push services.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-07")]
public sealed class WebPushUnitTests
{
    internal sealed record Pair(string Public, string Private);
    internal static Pair Keys()
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256); var p = ec.ExportParameters(true);
        return new(Base64Url.EncodeToString([4, .. p.Q.X!, .. p.Q.Y!]), Base64Url.EncodeToString(p.D!));
    }
    internal static WebPushVapid Vapid(Pair keys, string[]? hosts = null) =>
        WebPushVapid.From(new() { PublicKey = keys.Public, PrivateKeyReference = "POSEIDON_FICTIONAL_VAPID_KEY", Subject = "mailto:operator@example.invalid", AllowedHosts = hosts }, _ => keys.Private);

    // The browser side: its key pair and auth secret, and RFC 8291 decryption.
    internal sealed class Browser : IDisposable
    {
        private readonly ECDiffieHellman key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        public byte[] Auth { get; } = RandomNumberGenerator.GetBytes(16);
        public byte[] Public { get { var q = key.ExportParameters(false).Q; return [4, .. q.X!, .. q.Y!]; } }
        public string P256dh => Base64Url.EncodeToString(Public);
        public string AuthText => Base64Url.EncodeToString(Auth);
        public string Decrypt(byte[] body)
        {
            var salt = body[..16]; var rs = BinaryPrimitives.ReadUInt32BigEndian(body.AsSpan(16)); Assert.Equal(4096u, rs); Assert.Equal(65, body[20]);
            var serverPublic = body[21..86];
            using var server = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = serverPublic[1..33], Y = serverPublic[33..] } });
            var shared = key.DeriveRawSecretAgreement(server.PublicKey);
            var ikm = HKDF.Expand(HashAlgorithmName.SHA256, HKDF.Extract(HashAlgorithmName.SHA256, shared, Auth), 32, [.. "WebPush: info\0"u8, .. Public, .. serverPublic]);
            var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt);
            var cek = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, "Content-Encoding: aes128gcm\0"u8.ToArray());
            var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, "Content-Encoding: nonce\0"u8.ToArray());
            var cipher = body[86..^16]; var tag = body[^16..]; var plain = new byte[cipher.Length];
            using (var gcm = new AesGcm(cek, 16)) gcm.Decrypt(nonce, cipher, tag, plain);
            Assert.Equal(2, plain[^1]);
            return Encoding.UTF8.GetString(plain[..^1]);
        }
        public void Dispose() => key.Dispose();
    }

    internal sealed class PushService(params HttpStatusCode[] script) : HttpMessageHandler
    {
        private readonly Queue<HttpStatusCode> answers = new(script);
        public List<(Uri Uri, string? Authorization, string? Encoding, string? Ttl, byte[] Body)> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add((request.RequestUri!, request.Headers.TryGetValues("Authorization", out var a) ? a.Single() : null, request.Content!.Headers.ContentEncoding.SingleOrDefault(),
                request.Headers.TryGetValues("TTL", out var t) ? t.Single() : null, await request.Content.ReadAsByteArrayAsync(ct)));
            return new(answers.TryDequeue(out var s) ? s : HttpStatusCode.Created);
        }
    }
    internal sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory { public HttpClient CreateClient(string name) => new(handler, false); }

    [Fact]
    public void The_browser_opens_the_message_and_it_names_only_the_kind()
    {
        using var browser = new Browser();
        var body = WebPushCrypto.Encrypt(Encoding.UTF8.GetBytes(WebPushPolicy.Payload(WebPushPolicy.InboxKind)), browser.Public, browser.Auth);
        Assert.Equal("{\"v\":1,\"kind\":\"INBOX\"}", browser.Decrypt(body));
        // A fresh salt and sender key every time: two messages never look alike.
        Assert.NotEqual(body, WebPushCrypto.Encrypt(Encoding.UTF8.GetBytes(WebPushPolicy.Payload(WebPushPolicy.InboxKind)), browser.Public, browser.Auth));
        Assert.Throws<ArgumentException>(() => WebPushCrypto.Encrypt("x"u8, browser.Public[..64], browser.Auth));
    }

    [Fact]
    public void Without_keys_push_is_not_configured_and_a_half_or_wrong_key_stops_the_start()
    {
        Assert.False(WebPushVapid.From(new(), _ => null).Configured);
        Assert.Null(WebPushVapid.From(new(), _ => null).PublicKey);
        var keys = Keys(); var other = Keys();
        Assert.True(Vapid(keys).Configured);
        Assert.Throws<InvalidOperationException>(() => WebPushVapid.From(new() { PublicKey = keys.Public }, _ => keys.Private));
        Assert.Throws<InvalidOperationException>(() => WebPushVapid.From(new() { PublicKey = keys.Public, PrivateKeyReference = "POSEIDON_FICTIONAL_VAPID_KEY", Subject = "mailto:operator@example.invalid" }, _ => other.Private));
        Assert.Throws<InvalidOperationException>(() => WebPushVapid.From(new() { PublicKey = keys.Public, PrivateKeyReference = "POSEIDON_FICTIONAL_VAPID_KEY", Subject = "mailto:operator@example.invalid" }, _ => null));
        Assert.Throws<InvalidOperationException>(() => WebPushVapid.From(new() { PublicKey = keys.Public, PrivateKeyReference = "POSEIDON_FICTIONAL_VAPID_KEY", Subject = "http://plain.example.invalid" }, _ => keys.Private));
        Assert.Throws<InvalidOperationException>(() => WebPushVapid.From(new() { AllowedHosts = ["bad host"] }, _ => null));
        // The secret never appears in what a failed start says.
        var error = Assert.Throws<InvalidOperationException>(() => WebPushVapid.From(new() { PublicKey = keys.Public, PrivateKeyReference = "POSEIDON_FICTIONAL_VAPID_KEY", Subject = "mailto:operator@example.invalid" }, _ => other.Private));
        Assert.DoesNotContain(other.Private, error.Message, StringComparison.Ordinal); Assert.DoesNotContain("POSEIDON_FICTIONAL_VAPID_KEY", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_sender_posts_an_encrypted_message_with_a_verifiable_token_to_an_allowed_service_only()
    {
        var keys = Keys(); var vapid = Vapid(keys); using var browser = new Browser(); var service = new PushService(HttpStatusCode.Created, HttpStatusCode.Gone, HttpStatusCode.TooManyRequests, HttpStatusCode.BadRequest);
        var sender = new WebPushSender(new Factory(service), vapid, TimeProvider.System, NullLogger<WebPushSender>.Instance);
        var target = new PushTarget("https://fcm.googleapis.com/fcm/send/FICTIONAL-device", browser.P256dh, browser.AuthText);
        Assert.Equal(PushSendResult.Accepted, await sender.SendAsync(target, WebPushPolicy.DueKind, TestContext.Current.CancellationToken));
        var sent = Assert.Single(service.Requests);
        Assert.Equal(("aes128gcm", "86400"), (sent.Encoding, sent.Ttl));
        Assert.Equal("{\"v\":1,\"kind\":\"DUE_NOTICE\"}", browser.Decrypt(sent.Body));
        // vapid t=<jwt>, k=<public key>; the token is for the origin of the push service and verifies with the public key.
        var auth = sent.Authorization!; Assert.StartsWith("vapid t=", auth, StringComparison.Ordinal); Assert.EndsWith(", k=" + keys.Public, auth, StringComparison.Ordinal);
        var jwt = auth["vapid t=".Length..auth.IndexOf(',', StringComparison.Ordinal)].Split('.');
        var claims = JsonDocument.Parse(Base64Url.DecodeFromChars(jwt[1])).RootElement;
        Assert.Equal("https://fcm.googleapis.com", claims.GetProperty("aud").GetString()); Assert.Equal("mailto:operator@example.invalid", claims.GetProperty("sub").GetString());
        Assert.InRange(claims.GetProperty("exp").GetInt64() - DateTimeOffset.UtcNow.ToUnixTimeSeconds(), 3600, 12 * 3600);
        var q = Base64Url.DecodeFromChars(keys.Public);
        using (var verifier = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new() { X = q[1..33], Y = q[33..] } }))
            Assert.True(verifier.VerifyData(Encoding.ASCII.GetBytes(jwt[0] + "." + jwt[1]), Base64Url.DecodeFromChars(jwt[2]), HashAlgorithmName.SHA256));
        Assert.Equal(PushSendResult.Gone, await sender.SendAsync(target, WebPushPolicy.DueKind, TestContext.Current.CancellationToken));
        Assert.Equal(PushSendResult.Transient, await sender.SendAsync(target, WebPushPolicy.DueKind, TestContext.Current.CancellationToken));
        Assert.Equal(PushSendResult.Rejected, await sender.SendAsync(target, WebPushPolicy.DueKind, TestContext.Current.CancellationToken));
        // Never outside the allowed services, never without configuration.
        Assert.Equal(PushSendResult.Rejected, await sender.SendAsync(target with { Endpoint = "https://169.254.169.254/latest" }, WebPushPolicy.DueKind, TestContext.Current.CancellationToken));
        Assert.Equal(PushSendResult.Rejected, await new WebPushSender(new Factory(service), WebPushVapid.NotConfigured, TimeProvider.System, NullLogger<WebPushSender>.Instance).SendAsync(target, WebPushPolicy.DueKind, TestContext.Current.CancellationToken));
        Assert.Equal(4, service.Requests.Count);
    }
}
