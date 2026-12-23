using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using Poseidon.Domain;

namespace Poseidon.Api;

// UXF-05 operator configuration (Integration:Profiles). AllowPrivateAddresses lets a profile reach a company network (10/8, 172.16/12, 192.168/16,
// 100.64/10, fc00::/7) when POSEIDON runs inside it; loopback, link-local (cloud metadata 169.254.169.254), multicast and documentation ranges stay
// refused whatever is set. DeliveryPollSeconds outside 5..3600 switches the event delivery worker off.
public sealed class IntegrationProfileSettings
{
    public bool AllowPrivateAddresses { get; set; }
    public int DeliveryPollSeconds { get; set; } = 30;
    public bool DeliveryOn => DeliveryPollSeconds is >= 5 and <= 3600;
}

// One outbound call of a profile. Secret is the value read from the operator's store for this call only; it is in no answer, log or record.
internal sealed record ProfileCall(string Url, string AuthType, string? Secret, byte[]? Body, string EventType, Guid MessageId, DateTimeOffset At)
{ public override string ToString() => nameof(ProfileCall); }
// ErrorCode is one of IntegrationProfilePolicy.ResultCodes; the answer body of the other side is never read into a record.
internal sealed record ProfileCallResult(bool Ok, int? StatusCode, int DurationMs, string? ErrorCode)
{
    internal static ProfileCallResult Fail(string code, int? status = null, int duration = 0) => new(false, status, duration, code);
}
internal interface IIntegrationProfileTransport { Task<ProfileCallResult> SendAsync(ProfileCall call, CancellationToken ct); }

internal static class ProfileAddress
{
    private static readonly IPNetwork[] Private4 = [.. new[] { "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10" }.Select(x => IPNetwork.Parse(x))];
    private static readonly IPNetwork Private6 = IPNetwork.Parse("fc00::/7");
    // Public unicast always (PublicAddress); a private company network only when the operator allowed it. Nothing else, ever.
    internal static bool Allowed(IPAddress address, bool allowPrivate)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (PublicAddress.Is(address)) return true;
        if (!allowPrivate) return false;
        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => Private4.Any(n => n.Contains(address)),
            AddressFamily.InterNetworkV6 => address.ScopeId == 0 && Private6.Contains(address),
            _ => false
        };
    }
}

// https only, no proxy, no redirect, no cookie, no decompression, 5 s to connect and 10 s in all. The name is resolved for each connection, every
// result must be allowed, and the socket goes to a checked result, so a second lookup cannot change the target (DNS rebinding).
internal sealed class IntegrationProfileTransport(IntegrationProfileSettings settings, ILogger<IntegrationProfileTransport> logger, Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null) : IIntegrationProfileTransport
{
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(10), Connect = TimeSpan.FromSeconds(5);
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> resolve = resolve ?? ((host, ct) => Dns.GetHostAddressesAsync(host, ct));
    private sealed class NotSentException(string code) : IOException("not_sent") { public string Code { get; } = code; }

    public async Task<ProfileCallResult> SendAsync(ProfileCall call, CancellationToken ct)
    {
        if (EndpointAddress.Canonical(call.Url) != call.Url) return ProfileCallResult.Fail("NOT_CONFIGURED");
        string? authorization = null;
        switch (call.AuthType)
        {
            case IntegrationProfilePolicy.NoAuth: break;
            case IntegrationProfilePolicy.Bearer:
                if (string.IsNullOrWhiteSpace(call.Secret) || call.Secret.Any(c => c is <= ' ' or >= '\u007f')) return ProfileCallResult.Fail("SECRET_UNAVAILABLE");
                authorization = "Bearer " + call.Secret; break;
            case IntegrationProfilePolicy.Basic:
                if (call.Secret is not { } basic || basic.IndexOf(':') <= 0) return ProfileCallResult.Fail("SECRET_UNAVAILABLE");
                authorization = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(basic)); break;
            case IntegrationProfilePolicy.Hmac:
                if (string.IsNullOrEmpty(call.Secret) || call.Body == null) return ProfileCallResult.Fail("SECRET_UNAVAILABLE");
                break;
            default: return ProfileCallResult.Fail("NOT_CONFIGURED");
        }
        using var handler = Handler(); using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        using var message = new HttpRequestMessage(call.Body == null ? HttpMethod.Get : HttpMethod.Post, call.Url);
        message.Headers.UserAgent.ParseAdd("POSEIDON-Integration/1.0");
        message.Headers.TryAddWithoutValidation("X-Poseidon-Event", call.EventType);
        message.Headers.TryAddWithoutValidation("X-Poseidon-Delivery", call.MessageId.ToString("D"));
        if (authorization != null) message.Headers.TryAddWithoutValidation("Authorization", authorization);
        if (call.Body != null)
        {
            message.Content = new ByteArrayContent(call.Body); message.Content.Headers.ContentType = new("application/json");
            message.Headers.TryAddWithoutValidation("Idempotency-Key", call.MessageId.ToString("D"));
            if (call.AuthType == IntegrationProfilePolicy.Hmac)
            {
                var timestamp = call.At.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
                message.Headers.TryAddWithoutValidation("X-Poseidon-Timestamp", timestamp);
                message.Headers.TryAddWithoutValidation("X-Poseidon-Signature", "sha256=" + Signature(call.Secret!, timestamp, call.Body));
            }
        }
        var started = Stopwatch.GetTimestamp();
        int Elapsed() => (int)Math.Min(int.MaxValue, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        using var limited = CancellationTokenSource.CreateLinkedTokenSource(ct); limited.CancelAfter(Limit);
        try
        {
            using var answer = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, limited.Token);
            var status = (int)answer.StatusCode;
            return Refusal(status) is { } code ? ProfileCallResult.Fail(code, status, Elapsed()) : new(true, status, Elapsed(), null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (OperationCanceledException) { return ProfileCallResult.Fail("TIMEOUT", null, Elapsed()); }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            for (Exception? inner = e; inner != null; inner = inner.InnerException)
            {
                if (inner is NotSentException n) return ProfileCallResult.Fail(n.Code, null, Elapsed());
                if (inner is AuthenticationException) return ProfileCallResult.Fail("TLS_FAILED", null, Elapsed());
            }
            // The type only: messages of the platform can carry the address.
            logger.LogWarning("An integration profile call failed ({ExceptionType}).", e.GetType().Name);
            return ProfileCallResult.Fail("CONNECTION_FAILED", null, Elapsed());
        }
    }

    // HMAC-SHA256 over "<unix seconds>.<body>" with the secret as key, lower-case hex. The receiver recomputes it and rejects old timestamps.
    internal static string Signature(string secret, string timestamp, byte[] body)
    {
        var data = new byte[timestamp.Length + 1 + body.Length];
        Encoding.ASCII.GetBytes(timestamp.AsSpan(), data.AsSpan()); data[timestamp.Length] = (byte)'.'; body.CopyTo(data, timestamp.Length + 1);
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), data));
    }

    internal static string? Refusal(int status) => status switch
    {
        >= 200 and < 300 => null,
        >= 300 and < 400 => "REDIRECT_REFUSED",
        401 or 403 => "ACCESS_REFUSED",
        408 or 425 or 429 or >= 500 => "SOURCE_UNAVAILABLE",
        _ => "REQUEST_REFUSED"
    };

    private SocketsHttpHandler Handler()
    {
        var allowPrivate = settings.AllowPrivateAddresses;
        var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None, ConnectTimeout = Connect, MaxResponseHeadersLength = 32, PooledConnectionLifetime = TimeSpan.Zero,
            ConnectCallback = async (context, ct) =>
            {
                IPAddress[] found; try { found = await resolve(context.DnsEndPoint.Host, ct); } catch (SocketException) { throw new NotSentException("ADDRESS_NOT_RESOLVED"); }
                if (found.Length == 0) throw new NotSentException("ADDRESS_NOT_RESOLVED");
                if (!found.All(a => ProfileAddress.Allowed(a, allowPrivate))) throw new NotSentException("ADDRESS_NOT_PUBLIC");
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try { await socket.ConnectAsync(found, context.DnsEndPoint.Port, ct); return new NetworkStream(socket, true); }
                catch (SocketException) { socket.Dispose(); throw new NotSentException("CONNECTION_FAILED"); }
                catch { socket.Dispose(); throw; }
            } };
        handler.SslOptions = new SslClientAuthenticationOptions { EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13 };
        return handler;
    }
}
