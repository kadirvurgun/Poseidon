using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-03. What a channel may say about a reminder: the kind of record, the vessel, the date and the link. Nothing else is handed to a channel,
// so no channel can leak a person, a certificate number or a text. Address is personal: never logged, audited or stored unprotected.
public sealed record NoticeMessage(string Address, string Language, string Source, string? Detail, string? VesselName, DateOnly? DueDate, string Step, string Level, string Route)
{ public override string ToString() => nameof(NoticeMessage); }

// A way to reach a person outside the app. The outbox (NoticeDelivery), attempts, backoff, the access check before sending and the delivery
// status belong to the dispatcher and are the same for every channel. The in-app notice is no channel of this kind: it is written directly.
// A further channel registers one more implementation and adds its code to DueNoticePolicy.Channels.
public interface INoticeChannel
{
    string Code { get; }
    // False: this server cannot send. A new message is then recorded as NOT_CONFIGURED.
    bool Configured { get; }
    // Where this person is reached now; null when there is no confirmed address.
    Task<string?> AddressAsync(PoseidonDbContext db, Guid recipient, CancellationToken ct);
    Task<InvitationSendOutcome> SendAsync(NoticeMessage message, CancellationToken ct);
}

public sealed class EmailNoticeChannel(IIdentityMailTransport transport, InvitationDeliverySettings settings) : INoticeChannel
{
    public string Code => DueNoticePolicy.Email;
    public bool Configured => transport.Configured && Uri.TryCreate(settings.PublicBaseUrl, UriKind.Absolute, out _);

    // Only a confirmed address of an active account: an unconfirmed one may belong to somebody else.
    public async Task<string?> AddressAsync(PoseidonDbContext db, Guid recipient, CancellationToken ct) =>
        await db.LocalCredentials.AsNoTracking().Where(c => c.AccountId == recipient && c.Status == "Active" && c.EmailVerifiedAt != null).Select(c => c.Email).SingleOrDefaultAsync(ct) is { } email &&
        InvitationDeliveryPolicy.ValidEmail(email) ? email : null;

    public async Task<InvitationSendOutcome> SendAsync(NoticeMessage message, CancellationToken ct) =>
        await transport.SendAsync(NoticeMail.Compose(message, settings.PublicBaseUrl!), ct) switch
        {
            IdentityMailOutcome.Accepted => InvitationSendOutcome.Accepted,
            IdentityMailOutcome.NotConfigured => InvitationSendOutcome.NotConfigured,
            IdentityMailOutcome.PermanentFailure => InvitationSendOutcome.PermanentFailure,
            _ => InvitationSendOutcome.TransientFailure
        };
}

// Turkish for a person who uses Turkish, English for everybody else.
public static class NoticeMail
{
    private static readonly Dictionary<string, (string Tr, string En)> Words = new(StringComparer.Ordinal)
    {
        [DueNoticePolicy.VesselCertificate] = ("Gemi sertifikası", "Vessel certificate"), [DueNoticePolicy.CrewCertificate] = ("Mürettebat sertifikası", "Crew certificate"),
        [DueNoticePolicy.Drill] = ("Talim", "Drill"), [DueNoticePolicy.TrainingItem] = ("Eğitim planı kalemi", "Training plan item"), [DueNoticePolicy.TemporaryMoc] = ("Geçici değişiklik", "Temporary change"),
        [DueNoticePolicy.Endorsement] = ("onay belgesi (endorsement)", "endorsement"), [DueNoticePolicy.Unreadable] = ("kayıt okunamıyor", "record cannot be read"), [DueNoticePolicy.IntervalNotSet] = ("aralık belirlenmemiş", "no interval set"),
        ["FIRE"] = ("yangın", "fire"), ["COLLISION"] = ("çatışma", "collision"), ["GROUNDING"] = ("karaya oturma", "grounding"), ["FLOODING"] = ("su alma", "flooding"), ["POLLUTION"] = ("kirlilik", "pollution"),
        ["MOB"] = ("denize adam düşmesi", "man overboard"), ["BLACKOUT"] = ("enerji kaybı", "blackout"), ["STEERING_FAILURE"] = ("dümen arızası", "steering failure"), ["ABANDON_SHIP"] = ("gemiyi terk", "abandon ship"),
        ["MEDICAL"] = ("tıbbi acil durum", "medical emergency"), ["SECURITY"] = ("güvenlik", "security")
    };

    public static bool Turkish(string? language) => language != null && (language == "tr" || language.StartsWith("tr-", StringComparison.OrdinalIgnoreCase));

    public static IdentityMailMessage Compose(NoticeMessage m, string publicBaseUrl)
    {
        var tr = Turkish(m.Language);
        string Word(string code) => Words[code] is var w && tr ? w.Tr : w.En;
        var what = m.Detail == null ? Word(m.Source) : $"{Word(m.Source)} ({Word(m.Detail)})";
        // The name of the vessel is company text: one line, bounded.
        var vessel = SmtpInvitationMailer.OneLine(m.VesselName);
        var date = m.DueDate?.ToString(tr ? "dd.MM.yyyy" : "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var state = m.Step == DueNoticePolicy.ReviewStep ? tr ? "tarih yok, inceleme gerekiyor" : "no date, needs review" :
            m.Step == DueNoticePolicy.OverdueStep ? tr ? "süresi geçti" : "overdue" : tr ? "süresi yaklaşıyor" : "falls due soon";
        var lines = new List<string> { (tr ? "Konu: " : "What: ") + what };
        if (vessel.Length > 0) lines.Add((tr ? "Gemi: " : "Vessel: ") + vessel);
        lines.Add((tr ? "Son tarih: " : "Due date: ") + (date ?? (tr ? "bilinmiyor" : "unknown")));
        lines.Add((tr ? "Durum: " : "Status: ") + state);
        if (m.Level == DueNoticePolicy.Escalation) lines.Add(tr ? "İlk hatırlatmadan sonra tarih değişmediği için bu hatırlatma size iletildi." : "This reminder was passed on to you because the date did not change after the first reminder.");
        lines.Add(""); lines.Add(publicBaseUrl.TrimEnd('/') + m.Route); lines.Add("");
        lines.Add(tr ? "Kaydı görmek için oturum açın. Bu ileti hiçbir kaydı onaylamaz veya yenilemez." : "Sign in to see the record. This message approves or renews nothing.");
        return new(m.Address, $"POSEIDON: {what}, {state}", string.Join("\r\n", lines) + "\r\n\r\nPOSEIDON\r\n");
    }
}

// The address on a queued row, bound to tenant and row: a copied ciphertext does not decrypt. A lost key ring ends the row as payload_unavailable.
public sealed class NoticePayloadProtection(IDataProtectionProvider provider)
{
    private sealed record Payload(string Address, string Language);
    private IDataProtector For(Guid tenant, Guid delivery) => provider.CreateProtector("Poseidon.NoticeDelivery.Payload.v1", tenant.ToString("N"), delivery.ToString("N"));
    public string Protect(Guid tenant, Guid delivery, string address, string language) => For(tenant, delivery).Protect(JsonSerializer.Serialize(new Payload(address, language)));
    public (string Address, string Language)? Unprotect(Guid tenant, Guid delivery, string payload)
    {
        try { return JsonSerializer.Deserialize<Payload>(For(tenant, delivery).Unprotect(payload)) is { Address.Length: > 0, Language: not null } p ? (p.Address, p.Language) : null; }
        catch (Exception e) when (e is CryptographicException or JsonException or FormatException) { return null; }
    }
}
