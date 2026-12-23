using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-08 public read API keys: format, hash-only storage, scopes, life and state. Synthetic tenant ids only.
[Trait("Requirement", "NP-08")]
public sealed class PublicApiPolicyTests
{
    private static readonly Guid Tenant = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_key_names_its_tenant_and_only_the_hash_of_its_secret_is_kept()
    {
        var (token, hash, hint) = PublicApiPolicy.NewKey(Tenant);
        Assert.True(PublicApiPolicy.TryParse(token, out var tenant, out var secret));
        Assert.Equal(Tenant, tenant);
        Assert.Equal(PublicApiPolicy.Hash(secret), hash);
        Assert.Matches("^[0-9a-f]{64}$", hash);
        Assert.DoesNotContain(secret, hash, StringComparison.Ordinal);
        Assert.Equal(secret[..6], hint);
        Assert.NotEqual(token, PublicApiPolicy.NewKey(Tenant).Token);
        Assert.Throws<ArgumentException>(() => PublicApiPolicy.NewKey(Guid.Empty));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("psk.not-a-tenant.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("spl.aaaaaaaabbbbccccddddeeeeeeeeeeee.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("psk.aaaaaaaabbbbccccddddeeeeeeeeeeee.short")]
    [InlineData("psk.00000000000000000000000000000000.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("psk.aaaaaaaabbbbccccddddeeeeeeeeeeee.AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA+")]
    public void Anything_but_a_well_formed_key_is_no_key(string? token)
    {
        Assert.False(PublicApiPolicy.TryParse(token, out var tenant, out var secret));
        Assert.Equal((Guid.Empty, ""), (tenant, secret));
    }

    [Fact]
    public void The_key_is_read_only_from_a_bearer_header()
    {
        Assert.Equal("psk.x", PublicApiPolicy.Bearer("Bearer psk.x"));
        Assert.Null(PublicApiPolicy.Bearer("Basic cHNrOng="));
        Assert.Null(PublicApiPolicy.Bearer("bearer psk.x"));
        Assert.Null(PublicApiPolicy.Bearer(null));
    }

    [Fact]
    public void Name_scopes_and_days_are_checked_against_the_operator_limit()
    {
        Assert.Empty(PublicApiPolicy.Validate("KURGUSAL ERP okuyucu", [PublicApiPolicy.VesselsRead], 30, 90));
        var errors = PublicApiPolicy.Validate(" ", [], 0, 90);
        Assert.Equal(["required"], errors["name"]); Assert.Equal(["required"], errors["scopes"]); Assert.Equal(["out_of_range"], errors["days"]);
        Assert.Equal(["invalid"], PublicApiPolicy.Validate("KURGUSAL", ["crew.write"], 30, 90)["scopes"]);
        Assert.Equal(["invalid"], PublicApiPolicy.Validate("KURGUSAL", [PublicApiPolicy.VesselsRead, PublicApiPolicy.VesselsRead], 30, 90)["scopes"]);
        Assert.Equal(["out_of_range"], PublicApiPolicy.Validate("KURGUSAL", [PublicApiPolicy.VesselsRead], 91, 90)["days"]);
        // A token-shaped name is refused; the sample is assembled at run time so no token-shaped literal sits in the source.
        var tokenShaped = "gh" + "p_" + new string('A', 36);
        Assert.Equal(["secret_material_not_allowed"], PublicApiPolicy.Validate("token=" + tokenShaped, [PublicApiPolicy.VesselsRead], 30, 90)["name"]);
        Assert.Equal([PublicApiPolicy.PurchaseOrdersRead, PublicApiPolicy.VesselsRead], PublicApiPolicy.Normalized([PublicApiPolicy.VesselsRead, PublicApiPolicy.PurchaseOrdersRead, PublicApiPolicy.VesselsRead]));
    }

    [Fact]
    public void A_key_works_only_until_it_ends_or_is_revoked()
    {
        Assert.Equal(PublicApiPolicy.Active, PublicApiPolicy.State(T0.AddDays(1), null, T0));
        Assert.Equal(PublicApiPolicy.Expired, PublicApiPolicy.State(T0, null, T0));
        Assert.Equal(PublicApiPolicy.Revoked, PublicApiPolicy.State(T0.AddDays(1), T0, T0));
        Assert.False(PublicApiPolicy.Usable(T0.AddDays(1), T0.AddMinutes(-1), T0));
        Assert.True(PublicApiPolicy.Grants([PublicApiPolicy.VesselsRead], PublicApiPolicy.VesselsRead));
        Assert.False(PublicApiPolicy.Grants([PublicApiPolicy.VesselsRead], PublicApiPolicy.PurchaseOrdersRead));
    }
}
