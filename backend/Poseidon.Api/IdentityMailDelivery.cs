using System.Globalization;
using System.Net;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-B: identity mail outbox (identity.IdentityMails). Rows are added in the same unit of work as the token
// they carry (IdentityMailOutbox.Enqueue); this dispatcher sends them over the operator SMTP transport configured in the
// InvitationDelivery section. The payload (recipient, link or code) is data-protected and dropped once the row is Sent or
// Failed. Nothing personal is logged: the row id, kind, closed state and error code only. A token is NEVER shown to an
// administrator instead of a mail: without a transport, UAT needs an SMTP catcher (Mailpit).

public sealed record IdentityMailMessage(string To, string Subject, string Body);

public enum IdentityMailOutcome { Accepted, NotConfigured, TransientFailure, PermanentFailure }

public interface IIdentityMailTransport
{
    bool Configured { get; }
    Task<IdentityMailOutcome> SendAsync(IdentityMailMessage message, CancellationToken ct);
}

public sealed class SmtpIdentityMailTransport(InvitationDeliverySettings settings, ILogger<SmtpIdentityMailTransport> logger, Func<string, string?>? secrets = null)
    : IIdentityMailTransport
{
    private readonly Func<string, string?> secrets = secrets ?? Environment.GetEnvironmentVariable;
    public bool Configured => settings.Valid();

    public async Task<IdentityMailOutcome> SendAsync(IdentityMailMessage message, CancellationToken ct)
    {
        if (!Configured) return IdentityMailOutcome.NotConfigured;
        NetworkCredential? credential = null;
        if (settings.UserName != null)
        {
            string? secretValue;
            try { secretValue = OperatorSecretReferences.Resolve(settings.PasswordReference, secrets); }
            catch (InvalidOperationException) { secretValue = null; }
            if (secretValue == null) { logger.LogWarning("Identity e-mail transport credential is unavailable."); return IdentityMailOutcome.NotConfigured; }
            credential = new NetworkCredential(settings.UserName, secretValue);
        }
        try
        {
            using var mail = new MailMessage(new MailAddress(settings.From!), new MailAddress(message.To))
            {
                Subject = message.Subject, Body = message.Body, IsBodyHtml = false,
                BodyEncoding = System.Text.Encoding.UTF8, SubjectEncoding = System.Text.Encoding.UTF8,
            };
            using var client = new SmtpClient(settings.SmtpHost!, settings.SmtpPort)
            {
                EnableSsl = settings.Security == "StartTls", DeliveryMethod = SmtpDeliveryMethod.Network, UseDefaultCredentials = false,
                Credentials = credential, Timeout = settings.SendTimeoutSeconds * 1000,
            };
            await client.SendMailAsync(mail, ct);
            return IdentityMailOutcome.Accepted;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception e)
        {
            var outcome = SmtpInvitationMailer.Classify(e) == InvitationSendOutcome.PermanentFailure ? IdentityMailOutcome.PermanentFailure : IdentityMailOutcome.TransientFailure;
            logger.LogWarning("Identity e-mail attempt failed: {Outcome} ({ExceptionType}).", outcome, e.GetType().Name);
            return outcome;
        }
    }
}

// Plain-text TR/EN templates (TR when the account language is Turkish, otherwise EN; both carry a one-line note in the other
// language). Link or code only; no tenant data beyond the product name.
public static class IdentityMailTemplates
{
    public static IdentityMailMessage? Render(string kind, IdentityMailPayload p)
    {
        var tr = string.Equals(p.Language, "tr", StringComparison.OrdinalIgnoreCase);
        var name = SmtpInvitationMailer.OneLine(p.DisplayName);
        var hello = tr ? (name.Length > 0 ? $"Merhaba {name}," : "Merhaba,") : (name.Length > 0 ? $"Hello {name}," : "Hello,");
        string subject, body;
        switch (kind)
        {
            case "EmailVerification" when p.Link != null:
                subject = tr ? "POSEIDON e-posta adresinizi doğrulayın" : "Verify your POSEIDON e-mail address";
                body = tr ? $"{hello}\r\n\r\nE-posta adresinizi doğrulamak için bağlantıyı açın:\r\n\r\n{p.Link}\r\n\r\nBu isteği siz yapmadıysanız bu iletiyi dikkate almayın."
                          : $"{hello}\r\n\r\nOpen the link below to verify your e-mail address:\r\n\r\n{p.Link}\r\n\r\nIf you did not request this, ignore this message.";
                break;
            case "PasswordReset" when p.Link != null:
                subject = tr ? "POSEIDON parola sıfırlama" : "POSEIDON password reset";
                body = tr ? $"{hello}\r\n\r\nParolanızı sıfırlamak için bağlantıyı açın. Bağlantı bir kez kullanılabilir ve kısa sürede sona erer:\r\n\r\n{p.Link}\r\n\r\nBu isteği siz yapmadıysanız bu iletiyi dikkate almayın; parolanız değişmez."
                          : $"{hello}\r\n\r\nOpen the link below to reset your password. It works once and expires soon:\r\n\r\n{p.Link}\r\n\r\nIf you did not request this, ignore this message; your password stays unchanged.";
                break;
            case "EmailOtp" when p.Code != null:
                subject = tr ? "POSEIDON oturum açma kodu" : "POSEIDON sign-in code";
                body = tr ? $"{hello}\r\n\r\nOturum açma kodunuz: {p.Code}\r\n\r\nKod {LocalIdentityPolicy.EmailOtpMinutes} dakika geçerlidir. Bu kodu kimseyle paylaşmayın."
                          : $"{hello}\r\n\r\nYour sign-in code: {p.Code}\r\n\r\nThe code is valid for {LocalIdentityPolicy.EmailOtpMinutes} minutes. Never share it.";
                break;
            case "PasswordChanged":
                subject = tr ? "POSEIDON parolanız değiştirildi" : "Your POSEIDON password was changed";
                body = tr ? $"{hello}\r\n\r\nHesabınızın parolası değiştirildi ve diğer oturumlar kapatıldı. Bu değişikliği siz yapmadıysanız hemen yöneticinize başvurun."
                          : $"{hello}\r\n\r\nYour account password was changed and your other sessions were signed out. If you did not do this, contact your administrator now.";
                break;
            case "AccountLocked":
                subject = tr ? "POSEIDON hesabınız geçici olarak kilitlendi" : "Your POSEIDON account is temporarily locked";
                body = tr ? $"{hello}\r\n\r\nArt arda hatalı oturum açma denemeleri nedeniyle hesabınız geçici olarak kilitlendi. Bu denemeleri siz yapmadıysanız parolanızı sıfırlayın ve yöneticinize bildirin."
                          : $"{hello}\r\n\r\nYour account is temporarily locked after repeated failed sign-in attempts. If this was not you, reset your password and tell your administrator.";
                break;
            case "Invitation" when p.Link != null:
                subject = tr ? "POSEIDON daveti" : "POSEIDON invitation";
                body = tr ? $"{hello}\r\n\r\nPOSEIDON'a davet edildiniz. Daveti kabul etmek ve parolanızı belirlemek için bağlantıyı açın:\r\n\r\n{p.Link}"
                          : $"{hello}\r\n\r\nYou have been invited to POSEIDON. Open the link below to accept and set your password:\r\n\r\n{p.Link}";
                break;
            default:
                return null;
        }
        return new IdentityMailMessage(p.To, subject, body + "\r\n\r\nPOSEIDON\r\n");
    }
}

public sealed record IdentityMailDispatchResult(string Status, int Sent, int Retried, int Failed);

public sealed class IdentityMailDispatcher(IdentityDatabase databases, IdentitySecrets secrets, IIdentityMailTransport transport,
    InvitationDeliverySettings settings, TimeProvider time, ILogger<IdentityMailDispatcher> logger) : BackgroundService
{
    public const string ActorId = "system:identity-mail";
    public const int MaxAttempts = 5;
    internal static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);
    internal static readonly TimeSpan[] Backoff = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1)];
    private readonly SemaphoreSlim gate = new(1, 1);

    // Retry delay after the given failed attempt (1-based).
    public static TimeSpan Delay(int attempt) => Backoff[Math.Clamp(attempt - 1, 0, Backoff.Length - 1)];

    private PoseidonDbContext Open(Guid tenant) =>
        databases.As(tenant, new ActorContext(ActorId, "System", Guid.NewGuid().ToString("N"), Source: "IdentityMail"));

    public async Task<IdentityMailDispatchResult> RunOnceAsync(CancellationToken ct)
    {
        if (!await gate.WaitAsync(0, ct)) return new("Busy", 0, 0, 0);
        try
        {
            var now = time.GetUtcNow();
            Guid[] tenants;
            await using (var scan = databases.Locator(Guid.NewGuid().ToString("N")))
                tenants = await scan.IdentityMails.IgnoreQueryFilters().AsNoTracking().Where(m => m.State == "Queued" && m.NextAttemptAt <= now)
                    .Select(m => m.TenantId).Distinct().OrderBy(t => t).Take(64).ToArrayAsync(ct);
            int sent = 0, retried = 0, failed = 0;
            foreach (var tenant in tenants)
            {
                try
                {
                    await using var db = Open(tenant);
                    var ids = await db.IdentityMails.AsNoTracking().Where(m => m.State == "Queued" && m.NextAttemptAt <= now)
                        .OrderBy(m => m.NextAttemptAt).Select(m => m.Id).Take(Math.Clamp(settings.BatchSize, 1, 100)).ToArrayAsync(ct);
                    foreach (var id in ids)
                    {
                        switch (await DeliverAsync(db, id, ct))
                        {
                            case "Sent": sent++; break;
                            case "Queued": retried++; break;
                            case "Failed": failed++; break;
                        }
                    }
                }
                catch (Exception e) when (!(e is OperationCanceledException && ct.IsCancellationRequested))
                {
                    logger.LogWarning("Identity mail for one tenant could not be processed ({ExceptionType}).", e.GetType().Name);
                }
            }
            return new(tenants.Length == 0 ? "Idle" : "Dispatched", sent, retried, failed);
        }
        finally { gate.Release(); }
    }

    // One row: claim (attempt + lease through the row version), render, send, record. Returns the resulting state or null.
    internal async Task<string?> DeliverAsync(PoseidonDbContext db, Guid id, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var now = time.GetUtcNow();
        var row = await db.IdentityMails.SingleOrDefaultAsync(m => m.Id == id, ct);
        if (row == null || row.State != "Queued" || row.NextAttemptAt > now) return null;
        if (!transport.Configured)
            // Only the operator's deliberate fleet-wide Mode=Disabled finalizes; otherwise the row waits for a transport.
            return settings.SweepsUnsent ? await Finish(db, row, "Failed", "transport_disabled", now, ct) : null;
        if (row.Kind == "EmailOtp" && now - row.CreatedAt > TimeSpan.FromMinutes(LocalIdentityPolicy.EmailOtpMinutes))
            return await Finish(db, row, "Failed", "expired", now, ct);
        if (row.Attempts >= MaxAttempts) return await Finish(db, row, "Failed", "exhausted", now, ct);
        if (secrets.UnprotectMail(row.ProtectedPayload) is not { } payload || IdentityMailTemplates.Render(row.Kind, payload) is not { } message)
            return await Finish(db, row, "Failed", "payload_unavailable", now, ct);
        row.Attempts += 1;
        row.NextAttemptAt = now + Lease;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return null; }
        IdentityMailOutcome outcome;
        try { outcome = await transport.SendAsync(message, ct); }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            outcome = IdentityMailOutcome.TransientFailure;
            logger.LogWarning("Identity e-mail transport fault ({ExceptionType}).", e.GetType().Name);
        }
        now = time.GetUtcNow();
        return outcome switch
        {
            IdentityMailOutcome.Accepted => await Finish(db, row, "Sent", null, now, ct),
            IdentityMailOutcome.PermanentFailure => await Finish(db, row, "Failed", "rejected", now, ct),
            _ when row.Attempts >= MaxAttempts => await Finish(db, row, "Failed", "exhausted", now, ct),
            _ => await Retry(db, row, now, ct)
        };
    }

    private async Task<string?> Retry(PoseidonDbContext db, IdentityMail row, DateTimeOffset now, CancellationToken ct)
    {
        row.NextAttemptAt = now + Delay(row.Attempts);
        row.LastErrorCode = "transient";
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return null; }
        return "Queued";
    }

    private async Task<string?> Finish(PoseidonDbContext db, IdentityMail row, string state, string? code, DateTimeOffset now, CancellationToken ct)
    {
        row.State = state; row.LastErrorCode = code; row.ProtectedPayload = null;
        if (state == "Sent") row.SentAt = now;
        try { await db.SaveChangesAsync(ct); } catch (DbUpdateConcurrencyException) { return null; }
        logger.LogInformation("Identity mail {MailId} ({Kind}) is {State}{Code}.", row.Id, row.Kind, state, code is { } c ? " (" + c + ")" : "");
        return state;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception e) { logger.LogWarning("Identity mail dispatch is unavailable ({ExceptionType}).", e.GetType().Name); }
            var wait = transport.Configured && settings.PollSeconds is >= 1 and <= 3600 ? TimeSpan.FromSeconds(settings.PollSeconds) : TimeSpan.FromMinutes(5);
            try { await Task.Delay(wait, time, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

}
