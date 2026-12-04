using System.Net;
using System.Net.Http.Headers;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Poseidon.Domain;

namespace Poseidon.Api;

// Operator configuration (Integration:Runtime). PollSeconds outside 5..3600 switches the worker off; HTTPS connectors then cannot be activated.
public sealed class IntegrationRuntimeSettings { public int PollSeconds { get; set; } = 15; public bool WorkerOn => PollSeconds is >= 5 and <= 3600; }

// 63.02 §5: a connector names an entry; the operator says in which environment variable its value is (Integration:Secrets). The value is read at
// the moment of one request, is never kept, and is in no answer, log, event or error.
public sealed class IntegrationSecrets(IEnumerable<IntegrationSecrets.Entry> configured, Func<string, string?>? read = null)
{
    public sealed record Entry(Guid TenantId, Guid CompanyId, string SecretId, string VersionRef, string Reference) { public override string ToString() => nameof(Entry); }
    private sealed class Option { public Guid TenantId { get; set; } public Guid CompanyId { get; set; } public string? SecretId { get; set; } public string? VersionRef { get; set; } public string? Reference { get; set; } }
    private readonly Entry[] entries = [.. configured]; private readonly Func<string, string?> read = read ?? Environment.GetEnvironmentVariable;
    public static IntegrationSecrets Load(IConfiguration configuration)
    {
        Entry[] loaded = [.. (configuration.GetSection("Integration:Secrets").Get<Option[]>() ?? []).Select(o => o.TenantId == Guid.Empty || o.CompanyId == Guid.Empty || !SecretText.Reference(new(o.SecretId!, o.VersionRef!)) || !Name(o.Reference)
            ? throw new InvalidOperationException("integration_secret_entry_invalid") : new Entry(o.TenantId, o.CompanyId, o.SecretId!, o.VersionRef!, o.Reference!))];
        return loaded.Select(e => (e.TenantId, e.CompanyId, e.SecretId, e.VersionRef)).Distinct().Count() == loaded.Length ? new(loaded) : throw new InvalidOperationException("integration_secret_entry_duplicate");
    }
    private static bool Name(string? value) => value is { Length: > 0 and <= 80 } && char.IsAsciiLetterUpper(value[0]) && value.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_');
    internal string? Value(Guid tenant, Guid company, SecretReference? r)
    {
        if (r == null || entries.SingleOrDefault(e => e.TenantId == tenant && e.CompanyId == company && e.SecretId == r.SecretId && e.VersionRef == r.VersionRef) is not { } entry) return null;
        try { return OperatorSecretReferences.Resolve(entry.Reference, read); } catch (InvalidOperationException) { return null; }
    }
    public bool Available(Guid tenant, Guid company, SecretReference? r) => Value(tenant, company, r) != null;
}

// Vessel: only for the built-in fictional partner; it is never sent.
internal sealed record IntegrationRequest(string Address, string? TokenAddress, string AuthType, Func<string?> Secret, byte[]? Body, Guid RemoteKey, Guid Vessel) { public override string ToString() => nameof(IntegrationRequest); }
// Kind: OK, TRANSIENT (a later attempt may help), PERMANENT, UNKNOWN (an export was sent and its result is not known).
internal sealed record IntegrationAnswer(string Kind, string? Code, int? Status, byte[] Body)
{
    internal static IntegrationAnswer Fail(string kind, string code, int? status = null) => new(kind, code, status, []);
    public override string ToString() => nameof(IntegrationAnswer);
}
internal interface IIntegrationTransport { Task<IntegrationAnswer> SendAsync(IntegrationRequest request, CancellationToken ct); }

// The opt-in fictional partner (Integration:TestPartner:Enabled; startup stops in Production). It is answered inside the process and opens no
// connection. Its names end in ".invalid", which no resolver answers, so without the switch they lead nowhere.
internal static class IntegrationTestPartner
{
    internal const string Code = "FICTIONAL-PARTNER", DownCode = "FICTIONAL-PARTNER-DOWN", Address = "https://fictional-partner.invalid/feed", DownAddress = "https://fictional-partner.invalid/down";
    internal static readonly SecretReference Secret = new("fictional/test-partner", "v1");
    internal static bool Owns(string address) => address is Address or DownAddress;
    internal static bool Enabled(IConfiguration configuration, IHostEnvironment environment)
    {
        if (!configuration.GetValue("Integration:TestPartner:Enabled", false)) return false;
        return !environment.IsProduction() ? true : throw new InvalidOperationException("integration_test_partner_not_allowed");
    }
    // Three pieces of invented equipment. Their numbers depend on the vessel, so a second vessel does not collide with the first one.
    internal static byte[] Sample(Guid vessel) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        note = "FICTIONAL test data",
        items = new[] { ("FICTIONAL-ME-01", "FICTIONAL main engine", "Equipment"), ("FICTIONAL-PU-02", "FICTIONAL fire pump", "Equipment"), ("FICTIONAL-WI-03", "FICTIONAL towing winch", "Equipment") }.Select(x => new
        {
            id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.fictional.partner.v1:" + vessel.ToString("D") + ":" + x.Item1))[..16]), number = x.Item1, title = x.Item2, kind = x.Item3, maker = "FICTIONAL maker"
        })
    }, RiskCommands.Json);
    internal static IntegrationAnswer Answer(IntegrationRequest r) => r.Address == DownAddress ? r.Body != null ? IntegrationAnswer.Fail("UNKNOWN", "RESULT_UNKNOWN", 503) : IntegrationAnswer.Fail("TRANSIENT", "SOURCE_UNAVAILABLE", 503) : r.Body == null ? new("OK", null, 200, Sample(r.Vessel)) : new("OK", null, 202, []);
}

// One request to one allow-listed address. https only, no proxy, no redirect, no cookie, no decompression. The name is resolved for every
// connection, every result must be a public address, and the connection goes to a checked result, so a second lookup cannot change the target.
internal sealed class IntegrationTransport(bool testPartner, ILogger<IntegrationTransport> logger, Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null) : IIntegrationTransport
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30), Connect = TimeSpan.FromSeconds(10);
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> resolve = resolve ?? ((host, ct) => Dns.GetHostAddressesAsync(host, ct));
    // Raised before a byte of the request is sent, so the request was certainly not received.
    private sealed class NotSentException(string code, bool permanent) : IOException("not_sent") { public string Code { get; } = code; public bool Permanent { get; } = permanent; }

    public async Task<IntegrationAnswer> SendAsync(IntegrationRequest r, CancellationToken ct)
    {
        if (IntegrationTestPartner.Owns(r.Address)) return testPartner ? IntegrationTestPartner.Answer(r) : IntegrationAnswer.Fail("PERMANENT", "NOT_CONFIGURED");
        if (EndpointAddress.Canonical(r.Address) != r.Address || r.TokenAddress != null && EndpointAddress.Canonical(r.TokenAddress) != r.TokenAddress) return IntegrationAnswer.Fail("PERMANENT", "NOT_CONFIGURED");
        if (r.Secret() is not { } secret) return IntegrationAnswer.Fail("PERMANENT", "SECRET_UNAVAILABLE");
        X509Certificate2? certificate = null;
        try
        {
            if (r.AuthType == "MTLS")
            {
                using var pem = X509Certificate2.CreateFromPem(secret, secret);
                // SChannel needs a key that is not bound to the PEM object.
                certificate = X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pkcs12), null);
            }
            using var handler = Handler(certificate); using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            AuthenticationHeaderValue? bearer = null;
            if (r.AuthType == "OAUTH2_CLIENT")
            {
                if (r.TokenAddress == null || secret.IndexOf(':') <= 0) return IntegrationAnswer.Fail("PERMANENT", "SECRET_UNAVAILABLE");
                using var ask = new HttpRequestMessage(HttpMethod.Post, r.TokenAddress) { Content = new FormUrlEncodedContent([new("grant_type", "client_credentials")]) };
                ask.Headers.Authorization = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(secret)));
                var answer = await One(client, ask, 16 * 1024, false, ct); if (answer.Kind != "OK") return answer;
                if (Token(answer.Body) is not { } token) return IntegrationAnswer.Fail("PERMANENT", "ACCESS_REFUSED", answer.Status);
                bearer = new("Bearer", token);
            }
            else if (r.AuthType != "MTLS") return IntegrationAnswer.Fail("PERMANENT", "NOT_CONFIGURED");
            using var message = new HttpRequestMessage(r.Body == null ? HttpMethod.Get : HttpMethod.Post, r.Address); message.Headers.Authorization = bearer;
            if (r.Body != null) { message.Content = new ByteArrayContent(r.Body); message.Content.Headers.ContentType = new("application/json"); message.Headers.Add("Idempotency-Key", r.RemoteKey.ToString("D")); }
            return await One(client, message, IntegrationRuntime.MaxBytes, r.Body != null, ct);
        }
        catch (CryptographicException) { return IntegrationAnswer.Fail("PERMANENT", "SECRET_UNAVAILABLE"); }
        finally { certificate?.Dispose(); }
    }
    private static string? Token(byte[] body)
    {
        try
        {
            using var document = JsonDocument.Parse(body, new() { MaxDepth = 8 });
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("access_token", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() is { Length: > 0 and <= 8192 } token && token.All(c => c is > ' ' and < '\u007f') ? token : null;
        }
        catch (JsonException) { return null; }
    }
    private SocketsHttpHandler Handler(X509Certificate2? certificate)
    {
        var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None, ConnectTimeout = Connect, MaxResponseHeadersLength = 32, PooledConnectionLifetime = TimeSpan.Zero,
            ConnectCallback = async (context, ct) =>
            {
                IPAddress[] found; try { found = await resolve(context.DnsEndPoint.Host, ct); } catch (SocketException) { throw new NotSentException("ADDRESS_NOT_RESOLVED", false); }
                if (found.Length == 0) throw new NotSentException("ADDRESS_NOT_RESOLVED", false);
                if (!found.All(PublicAddress.Is)) throw new NotSentException("ADDRESS_NOT_PUBLIC", true);
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try { await socket.ConnectAsync(found, context.DnsEndPoint.Port, ct); return new NetworkStream(socket, true); }
                catch (SocketException) { socket.Dispose(); throw new NotSentException("CONNECTION_FAILED", false); }
                catch { socket.Dispose(); throw; }
            } };
        // The normal certificate check of the platform stays; nothing relaxes it.
        handler.SslOptions = new SslClientAuthenticationOptions { EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 };
        if (certificate != null) handler.SslOptions.ClientCertificates = [certificate];
        return handler;
    }
    // After an export was sent, a lost answer does not say whether it arrived. Such a result is never repeated without a person.
    private static IntegrationAnswer Lost(string code, bool export, int? status = null) => export ? IntegrationAnswer.Fail("UNKNOWN", "RESULT_UNKNOWN", status) : IntegrationAnswer.Fail("TRANSIENT", code, status);
    internal static IntegrationAnswer? Refusal(int status, bool export) => status switch
    {
        >= 200 and < 300 => null,
        >= 300 and < 400 => IntegrationAnswer.Fail("PERMANENT", "REDIRECT_REFUSED", status),
        401 or 403 => IntegrationAnswer.Fail("PERMANENT", "ACCESS_REFUSED", status),
        // A gateway can answer 429 or 503 after the content has passed, so for an export these say nothing about its arrival either.
        408 or 425 or 429 or >= 500 => Lost("SOURCE_UNAVAILABLE", export, status),
        _ => IntegrationAnswer.Fail("PERMANENT", "REQUEST_REFUSED", status)
    };
    private async Task<IntegrationAnswer> One(HttpClient client, HttpRequestMessage message, int limit, bool export, CancellationToken ct)
    {
        IntegrationAnswer Lost(string code) => IntegrationTransport.Lost(code, export);
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(ct); limited.CancelAfter(Limit);
        try
        {
            using var answer = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, limited.Token); var status = (int)answer.StatusCode;
            if (Refusal(status, export) is { } refused) return refused;
            if (export) return new("OK", null, status, []);
            if (answer.Content.Headers.ContentType?.MediaType is not { } type || type != "application/json" && !type.EndsWith("+json", StringComparison.Ordinal)) return IntegrationAnswer.Fail("PERMANENT", "ANSWER_TYPE_INVALID", status);
            if (answer.Content.Headers.ContentLength > limit) return IntegrationAnswer.Fail("PERMANENT", "ANSWER_TOO_LARGE", status);
            await using var stream = await answer.Content.ReadAsStreamAsync(limited.Token); using var buffer = new MemoryStream(); var chunk = new byte[16384]; int count;
            while ((count = await stream.ReadAsync(chunk, limited.Token)) > 0)
            {
                if (buffer.Length + count > limit) return IntegrationAnswer.Fail("PERMANENT", "ANSWER_TOO_LARGE", status);
                buffer.Write(chunk, 0, count);
            }
            return new("OK", null, status, buffer.ToArray());
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return Lost("TIMEOUT"); }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            for (var inner = e; inner != null; inner = inner.InnerException!)
            {
                if (inner is NotSentException n) return IntegrationAnswer.Fail(n.Permanent ? "PERMANENT" : "TRANSIENT", n.Code);
                if (inner is AuthenticationException) return IntegrationAnswer.Fail("PERMANENT", "TLS_FAILED");
                if (inner.InnerException == null) break;
            }
            // The type only: messages of the platform can carry the address.
            logger.LogWarning("An integration request failed ({ExceptionType}).", e.GetType().Name);
            return Lost("CONNECTION_FAILED");
        }
    }
}
