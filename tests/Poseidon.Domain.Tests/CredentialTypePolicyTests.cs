using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// STCW-02 (53.01 §9; PO-20261219-02 paragraph 79-99): document type catalog rules.
public sealed class CredentialTypePolicyTests
{
    private static CredentialTypePolicy.TypeDraft Valid(string code = "STCW-III-2-COC") =>
        new(code, "STCW III/2 CoC", "Coc", "STCW III/2", 60, false, true, [90, 60, 30, 7, 0], ["STCW-III-1-COC"], null);

    [Fact]
    public void A_complete_draft_has_no_errors()
    {
        Assert.Empty(CredentialTypePolicy.Errors(Valid()));
        Assert.Empty(CredentialTypePolicy.Errors(Valid("stcw-vi-1-bst")));
    }

    [Fact]
    public void Closed_values_and_bounds_are_enforced()
    {
        var e = CredentialTypePolicy.Errors(new("bad code!", " ", "Other", new string('x', 201), 0, null, null, [400, 30, 30], ["SELF", "x y"], null));
        Assert.Equal(["code", "defaultValidityMonths", "group", "name", "noExpiryAllowed", "noticeDays", "stcwReference", "substitutes"], e.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_type_without_expiry_has_no_default_validity()
    {
        var e = CredentialTypePolicy.Errors(Valid() with { NoExpiryAllowed = true });
        Assert.Equal(["no_expiry_has_no_validity"], e["defaultValidityMonths"]);
        Assert.Empty(CredentialTypePolicy.Errors(Valid() with { NoExpiryAllowed = true, DefaultValidityMonths = null }));
    }

    [Fact]
    public void A_type_cannot_substitute_itself()
    {
        Assert.Contains("substitutes", CredentialTypePolicy.Errors(Valid() with { Substitutes = ["stcw-iii-2-coc"] }).Keys);
    }

    [Theory]
    [InlineData("Draft", "Active", true)]
    [InlineData("Draft", "Cancelled", true)]
    [InlineData("Active", "Retired", true)]
    [InlineData("Active", "Draft", false)]
    [InlineData("Retired", "Active", false)]
    [InlineData("Cancelled", "Active", false)]
    [InlineData("Draft", "Retired", false)]
    public void Only_forward_transitions_are_allowed(string from, string to, bool allowed) =>
        Assert.Equal(allowed, CredentialTypePolicy.CanTransition(from, to));

    [Fact]
    public void Notice_days_are_kept_distinct_and_descending()
    {
        Assert.Equal([90, 30, 7, 0], CredentialTypePolicy.Notice([7, 90, 0, 30])!);
        Assert.Null(CredentialTypePolicy.Notice([]));
        Assert.Equal([60, 7], CredentialTypePolicy.Split(CredentialTypePolicy.Join([60, 7]))!);
        Assert.Equal(["STCW-II-1-COC"], CredentialTypePolicy.SplitCodes(CredentialTypePolicy.JoinCodes(["stcw-ii-1-coc", "STCW-II-1-COC"])));
    }

    [Fact]
    public void A_holder_of_a_higher_certificate_satisfies_the_lower_requirement()
    {
        var master = CredentialTypePolicy.Candidates.Single(x => x.Code == "STCW-II-2-COC-MASTER");
        Assert.Contains("STCW-II-1-COC", CredentialTypePolicy.Satisfies(master.Code, master.Substitutes));
    }

    [Fact]
    public void Candidate_content_is_valid_unique_and_self_consistent()
    {
        var codes = CredentialTypePolicy.Candidates.Select(x => x.Code).ToArray();
        Assert.Equal(codes.Length, codes.Distinct(StringComparer.Ordinal).Count());
        foreach (var k in CredentialTypePolicy.Candidates)
        {
            Assert.Empty(CredentialTypePolicy.Errors(new(k.Code, k.Name, k.Group, k.Reference, k.ValidityMonths, k.NoExpiry, k.Endorsement, null, k.Substitutes, null)));
            Assert.All(k.Substitutes, s => Assert.Contains(s, codes));
        }
        // STCW I/9: a medical certificate is valid for at most two years; CoC revalidation is every five years.
        Assert.Equal(24, CredentialTypePolicy.Candidates.Single(x => x.Code == "STCW-I-9-MEDICAL").ValidityMonths);
        Assert.All(CredentialTypePolicy.Candidates.Where(x => x.Group == "Coc"), x => Assert.Equal(60, x.ValidityMonths));
    }
}
