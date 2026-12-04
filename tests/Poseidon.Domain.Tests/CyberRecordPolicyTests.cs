using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SCREENS-CYBER pure rules (63.06 CYP-002..012).
public sealed class CyberRecordPolicyTests
{
    private static CyberControlContent Control(string implementation = "NOT_IMPLEMENTED", string impact = "POTENTIAL", string restriction = "MONITOR", Guid[]? evidence = null) => new("FICTIONAL-C1", "FICTIONAL control", "scope", "role", null,
        "UNKNOWN", "MALWARE", "statement", "UNKNOWN", "UNKNOWN", impact, "consequence", restriction, implementation, "observation", DateTimeOffset.UnixEpoch, null, [Guid.NewGuid()], evidence ?? []);

    [Theory]
    [InlineData("password: hunter2", CyberTextPolicy.Secret)]
    [InlineData("Parola = deniz123", CyberTextPolicy.Secret)]
    [InlineData("kullanıcı şifresi: deniz123", CyberTextPolicy.Secret)]
    [InlineData("API key: abcdef", CyberTextPolicy.Secret)]
    [InlineData("https://user:pass@example.invalid", CyberTextPolicy.Secret)]
    [InlineData("-----BEGIN RSA " + "PRIVATE KEY-----", CyberTextPolicy.Secret)]
    [InlineData("server 192.168.1.10", CyberTextPolicy.Network)]
    [InlineData("segment 10.0.0.0/8.", CyberTextPolicy.Network)]
    [InlineData("fe80::1 answers", CyberTextPolicy.Network)]
    [InlineData("2001:db8:0:1:1:1:1:1", CyberTextPolicy.Network)]
    [InlineData("00-1A-2B-3C-4D-5E", CyberTextPolicy.Network)]
    [InlineData("00:1a:2b:3c:4d:5e", CyberTextPolicy.Network)]
    [InlineData("open tcp/502", CyberTextPolicy.Network)]
    [InlineData("published at exploit-db.com", CyberTextPolicy.Exploit)]
    [InlineData("payload: 90 90", CyberTextPolicy.Exploit)]
    public void Secrets_addresses_and_exploit_text_are_refused(string text, string code) => Assert.Equal(code, CyberTextPolicy.Refusal(null, "", text));

    [Theory]
    [InlineData("The password was changed by the master at 12:30:45")]
    [InlineData("Parola politikası gözden geçirildi; şifreler değiştirildi")]
    [InlineData("Software version 4.12.7, position 41.015 N, port side console 3")]
    [InlineData("Olay 04.12.2026 08:15 saatinde köprüüstünde fark edildi")]
    [InlineData("A vulnerability was reported by the maker; details are kept by the maker")]
    public void Ordinary_text_is_accepted(string text) => Assert.Null(CyberTextPolicy.Refusal(text));

    [Fact]
    public void Control_content_is_only_reviewed_by_steps_and_reviewed_content_is_revised_not_edited()
    {
        var allowed = (from s in CyberControlPolicy.States from a in CyberControlPolicy.Actions.Concat(CyberControlPolicy.Decisions) where CyberControlPolicy.Next(s, a) != null select s + ">" + a + ">" + CyberControlPolicy.Next(s, a)).ToArray();
        Assert.Equal(["DRAFT>SUBMIT>IN_REVIEW", "DRAFT>RETIRE>RETIRED", "IN_REVIEW>APPROVE>APPROVED", "IN_REVIEW>RETURN>RETURNED", "IN_REVIEW>REJECT>REJECTED", "RETURNED>SUBMIT>IN_REVIEW", "RETURNED>RETIRE>RETIRED",
            "APPROVED>REVISE>DRAFT", "APPROVED>RETIRE>RETIRED", "REJECTED>REVISE>DRAFT", "REJECTED>RETIRE>RETIRED"], allowed);
        Assert.All(CyberControlPolicy.States, s => Assert.Equal(s is "DRAFT" or "RETURNED", CyberControlPolicy.Editable(s)));
        Assert.All(CyberControlPolicy.Decisions, a => Assert.True(CyberControlPolicy.NeedsReason(a)));
    }

    [Fact]
    public void A_claim_needs_evidence_and_an_unknown_impact_on_ot_needs_a_restriction()
    {
        Assert.Empty(CyberControlPolicy.Missing(Control(), ["OT"]));
        Assert.Equal(["evidenceIds"], CyberControlPolicy.Missing(Control("IMPLEMENTED"), ["OT"])); Assert.Empty(CyberControlPolicy.Missing(Control("IMPLEMENTED", evidence: [Guid.NewGuid()]), ["OT"]));
        Assert.Equal(["evidenceIds"], CyberControlPolicy.Missing(Control(impact: "NONE_IDENTIFIED"), ["IT"]));
        foreach (var itOt in new[] { "OT", "INTEGRATED", null }) Assert.Equal(["proposedRestriction"], CyberControlPolicy.Missing(Control(impact: "UNKNOWN", restriction: "NONE"), ["IT", itOt]));
        Assert.Empty(CyberControlPolicy.Missing(Control(impact: "UNKNOWN", restriction: "NONE"), ["IT"]));
        Assert.Contains("assetIds", CyberControlPolicy.Missing(Control() with { AssetIds = [] }, []));
    }

    [Fact]
    public void Readiness_has_no_positive_result_and_missing_data_stays_unknown()
    {
        Assert.Equal(["FAIL", "UNKNOWN"], CyberReadinessPolicy.Results);
        CyberReadinessPolicy.Asset[] assets = [new("OT", "HIGH")]; CyberReadinessPolicy.Control good = new(Control("IMPLEMENTED", "NONE_IDENTIFIED", evidence: [Guid.NewGuid()]), false, true);
        // The best possible records still leave the sources that do not exist.
        var best = CyberReadinessPolicy.Assess(assets, [good], []); Assert.Equal("UNKNOWN", best.Result); Assert.Equal(CyberReadinessPolicy.AlwaysMissing, best.Reasons);
        var empty = CyberReadinessPolicy.Assess([], [], []); Assert.Equal("UNKNOWN", empty.Result); Assert.Contains("NO_ASSETS_RECORDED", empty.Reasons); Assert.Contains("NO_REVIEWED_CONTROL", empty.Reasons);
        var hidden = CyberReadinessPolicy.Assess(null, null, null); Assert.Equal("UNKNOWN", hidden.Result); Assert.Equal(["ASSETS_WITHHELD", "CONTROLS_WITHHELD", "INCIDENTS_WITHHELD"], hidden.Reasons.Take(3));
        Assert.Contains("EVIDENCE_NOT_VERIFIED", CyberReadinessPolicy.Assess(assets, [good with { EvidenceVerified = false }], []).Reasons); Assert.Contains("EVIDENCE_WITHHELD", CyberReadinessPolicy.Assess(assets, [good with { EvidenceVerified = null }], []).Reasons);
        Assert.Contains("ASSET_NOT_CLASSIFIED", CyberReadinessPolicy.Assess([new(null, "HIGH")], [good], []).Reasons); Assert.Contains("INCIDENT_OPEN", CyberReadinessPolicy.Assess(assets, [good], [new("REPORTED", "UNKNOWN")]).Reasons);
        // A known failure is not hidden by unknown or withheld sources; an unreviewed statement is not a known failure.
        Assert.Equal("FAIL", CyberReadinessPolicy.Assess(null, [good, new(Control(), false, true)], null).Result);
        Assert.Equal("FAIL", CyberReadinessPolicy.Assess(assets, [good], [new("TRIAGED", "ACTUAL")]).Result);
        Assert.Equal("UNKNOWN", CyberReadinessPolicy.Assess(assets, [new(null, true, true)], []).Result);
    }

    [Fact]
    public void A_case_cannot_be_closed_and_a_containment_cannot_be_authorized_without_their_sources()
    {
        Assert.Equal(["REPORTED", "TRIAGED", "CONTAINMENT_COORDINATION"], CyberIncidentPolicy.States); Assert.Equal("closure_sources_missing", CyberIncidentPolicy.Refusal("REQUEST_CLOSURE")); Assert.Equal("containment_runbook_missing", CyberIncidentPolicy.Refusal("NO_CONTAINMENT"));
        Assert.Null(CyberIncidentPolicy.Refusal("TRIAGE")); Assert.All(CyberIncidentPolicy.Severities, s => Assert.Equal(s == "UNASSESSED", CyberIncidentPolicy.SeverityAvailable(s)));
        Assert.True(CyberIncidentPolicy.Time("EXACT", DateTimeOffset.UnixEpoch, null)); Assert.False(CyberIncidentPolicy.Time("EXACT", null, null)); Assert.False(CyberIncidentPolicy.Time("UNKNOWN", null, null)); Assert.True(CyberIncidentPolicy.Time("UNKNOWN", null, "time was not noted"));
        Assert.Null(CyberContainmentPolicy.Next("SUBMITTED", "AUTHORIZE")); Assert.DoesNotContain("AUTHORIZED", CyberContainmentPolicy.States); Assert.Null(CyberContainmentPolicy.Next("RETURNED", "REJECT"));
        foreach (var itOt in new[] { "OT", "INTEGRATED", null }) Assert.Equal("operational_authorization_missing", CyberContainmentPolicy.AuthorizationRefusal("ACCOUNT_REQUEST", itOt));
        Assert.Equal("containment_runbook_missing", CyberContainmentPolicy.AuthorizationRefusal("ACCOUNT_REQUEST", "IT")); Assert.Equal("operational_authorization_missing", CyberContainmentPolicy.AuthorizationRefusal("MANUAL_OT_TASK", "IT"));
    }
}
