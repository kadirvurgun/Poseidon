using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UAT5 T26; 52.02 paragraph:152. Invented people only.
[Trait("Requirement", "UAT5-T26")]
public sealed class SelfAuthorizationPolicyTests
{
    private static readonly Guid Named = Guid.Parse("00000000-0000-4000-8000-0000000000a1"), Other = Guid.Parse("00000000-0000-4000-8000-0000000000a2");

    [Fact]
    public void A_named_person_never_approves_but_may_return_or_reject()
    {
        Assert.True(SelfAuthorizationPolicy.Blocks("APPROVE", Named, [Other, Named]));
        Assert.False(SelfAuthorizationPolicy.Blocks("RETURN", Named, [Named]));
        Assert.False(SelfAuthorizationPolicy.Blocks("REJECT", Named, [Named]));
    }

    [Fact]
    public void A_person_who_is_not_named_approves()
    {
        Assert.False(SelfAuthorizationPolicy.Blocks("APPROVE", Other, [Named]));
        Assert.False(SelfAuthorizationPolicy.Blocks("APPROVE", Other, []));
        Assert.Equal("self_authorization", SelfAuthorizationPolicy.Code);
    }
}
