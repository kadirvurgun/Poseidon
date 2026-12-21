using System.Buffers.Text;
using System.Security.Cryptography;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-07: which push endpoints the server may post to, what a push message may say, and that the mobile inbox never offers RELEASE or GO.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-07")]
public sealed class WebPushPolicyTests
{
    private static readonly string[] Hosts = WebPushPolicy.DefaultHosts;
    private static string Key()
    {
        using var ec = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256); var q = ec.ExportParameters(false).Q;
        return Base64Url.EncodeToString([4, .. q.X!, .. q.Y!]);
    }

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/FICTIONAL-token", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/FICTIONAL", true)]
    [InlineData("https://wns2-db5p.notify.windows.com/w/?token=FICTIONAL", true)]
    [InlineData("https://web.push.apple.com/FICTIONAL", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/x", false)]
    [InlineData("https://fcm.googleapis.com:8443/fcm/send/x", false)]
    [InlineData("https://user:pw@fcm.googleapis.com/x", false)]
    [InlineData("https://fcm.googleapis.com.example.invalid/x", false)]
    [InlineData("https://evilfcm.googleapis.com.attacker.invalid/x", false)]
    [InlineData("https://127.0.0.1/x", false)]
    [InlineData("https://localhost/x", false)]
    [InlineData("https://metadata.internal/x", false)]
    [InlineData("https://fcm.googleapis.com/x#fragment", false)]
    [InlineData("https://fcm.googleapis.com/x y", false)]
    [InlineData("", false)]
    public void Only_a_known_push_service_over_https_is_an_endpoint(string endpoint, bool valid) => Assert.Equal(valid, WebPushPolicy.ValidEndpoint(endpoint, Hosts));

    [Fact]
    public void An_endpoint_is_bounded_and_the_operator_list_decides()
    {
        Assert.False(WebPushPolicy.ValidEndpoint("https://fcm.googleapis.com/" + new string('a', WebPushPolicy.MaxEndpoint), Hosts));
        Assert.False(WebPushPolicy.ValidEndpoint("https://push.example.invalid/x", Hosts));
        Assert.True(WebPushPolicy.ValidEndpoint("https://push.example.invalid/x", ["push.example.invalid"]));
        Assert.False(WebPushPolicy.ValidEndpoint("https://fcm.googleapis.com/x", ["push.example.invalid"]));
    }

    [Fact]
    public void Keys_are_a_p256_point_and_sixteen_secret_bytes()
    {
        var auth = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
        Assert.True(WebPushPolicy.ValidKeys(Key(), auth));
        Assert.False(WebPushPolicy.ValidKeys(Key(), Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(15))));
        Assert.False(WebPushPolicy.ValidKeys(Base64Url.EncodeToString(new byte[65]), auth));
        Assert.False(WebPushPolicy.ValidKeys(Key() + "=", auth));
        Assert.False(WebPushPolicy.ValidKeys(null, auth));
        Assert.False(WebPushPolicy.ValidKeys(Key(), "not base64!"));
    }

    [Fact]
    public void A_push_message_says_only_its_kind()
    {
        Assert.Equal("{\"v\":1,\"kind\":\"INBOX\"}", WebPushPolicy.Payload(WebPushPolicy.InboxKind));
        Assert.Equal("{\"v\":1,\"kind\":\"DUE_NOTICE\"}", WebPushPolicy.Payload(WebPushPolicy.DueKind));
        Assert.Throws<ArgumentOutOfRangeException>(() => WebPushPolicy.Payload("RELEASE"));
    }

    [Fact]
    public void A_person_switches_push_off_per_source_and_for_the_inbox()
    {
        string[] muted = [DueNoticePolicy.Drill, WebPushPolicy.InboxKind];
        Assert.True(WebPushPolicy.Muted(WebPushPolicy.InboxKind, null, muted));
        Assert.True(WebPushPolicy.Muted(WebPushPolicy.DueKind, DueNoticePolicy.Drill, muted));
        Assert.False(WebPushPolicy.Muted(WebPushPolicy.DueKind, DueNoticePolicy.VesselCertificate, muted));
        // A mandatory reminder is guaranteed in the app only; push may be switched off like e-mail.
        Assert.True(DueNoticePolicy.Muted(DueNoticePolicy.Push, true, DueNoticePolicy.Drill, [], [], muted));
        Assert.False(DueNoticePolicy.Muted(DueNoticePolicy.Push, true, DueNoticePolicy.VesselCertificate, [], [], muted));
        Assert.True(WebPushPolicy.ValidMutes(muted)); Assert.False(WebPushPolicy.ValidMutes(["EMAIL"])); Assert.False(WebPushPolicy.ValidMutes([WebPushPolicy.InboxKind, WebPushPolicy.InboxKind]));
        Assert.Contains(DueNoticePolicy.Push, DueNoticePolicy.Channels);
    }

    [Fact]
    public void A_device_name_is_one_short_line()
    {
        Assert.True(WebPushPolicy.ValidLabel(null)); Assert.True(WebPushPolicy.ValidLabel("FICTIONAL phone"));
        Assert.False(WebPushPolicy.ValidLabel(" padded")); Assert.False(WebPushPolicy.ValidLabel("two\nlines")); Assert.False(WebPushPolicy.ValidLabel(new string('x', WebPushPolicy.MaxLabel + 1)));
    }

    [Fact]
    public void The_mobile_inbox_never_offers_a_release_or_go_decision()
    {
        // Every definable workflow subject is offered; none of them is a RELEASE or GO decision.
        Assert.All(WorkflowCatalog.DefinableCodes, code => Assert.True(MobileInboxPolicy.Offers(code), code));
        Assert.DoesNotContain(WorkflowCatalog.DefinableCodes, code => MobileInboxPolicy.NeverOffered.Any(n => code == n || code.StartsWith(n + "_", StringComparison.Ordinal) || code.EndsWith("_" + n, StringComparison.Ordinal)));
        Assert.All(MobileInboxPolicy.NeverOffered, code => Assert.False(MobileInboxPolicy.Offers(code)));
        Assert.False(MobileInboxPolicy.Offers("UNKNOWN_SUBJECT"));
    }
}
