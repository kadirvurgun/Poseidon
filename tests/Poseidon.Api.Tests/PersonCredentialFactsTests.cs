using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// STCW-01/02 QA finding 1: the endorsement need of a person document is read from the published catalog type.
// Without a published type and without a recorded endorsement it stays unknown. Pure unit test (no host, no PostgreSQL).
public sealed class PersonCredentialFactsTests
{
    private static PersonCredential Row(string? type, string? endorsementNumber = null) =>
        new() { Id = Guid.NewGuid(), PersonId = Guid.NewGuid(), TypeCode = type, EndorsementNumber = endorsementNumber, CreatedBy = "fictional-author" };

    [Fact]
    [Trait("Requirement", "STCW-02")]
    public void Endorsement_need_comes_from_the_published_type_and_stays_unknown_without_one()
    {
        var catalog = new Dictionary<string, bool>(StringComparer.Ordinal) { ["FICTIONAL-BST"] = false, ["FICTIONAL-COC"] = true };
        Assert.False(PersonCredentialFacts.Endorsement(Row("FICTIONAL-BST"), catalog));
        Assert.True(PersonCredentialFacts.Endorsement(Row("FICTIONAL-COC"), catalog));
        Assert.Null(PersonCredentialFacts.Endorsement(Row("FICTIONAL-UNPUBLISHED"), catalog));
        Assert.Null(PersonCredentialFacts.Endorsement(Row(null), catalog));
        Assert.Null(PersonCredentialFacts.Endorsement(Row("FICTIONAL-BST"), null));
        // A recorded endorsement always means it is needed, whatever the catalog says.
        Assert.True(PersonCredentialFacts.Endorsement(Row("FICTIONAL-BST", "FICTIONAL-END-1"), catalog));
        Assert.False(PersonCredentialFacts.Fact(Row("FICTIONAL-BST"), catalog, new HashSet<Guid>()).EndorsementRequired);
    }

    // UAT 23.12 decision (NP-02 rule on person documents): a Verified document is a current verification only while the verifier's recorded
    // CredentialVerification appointment still holds; without it the verification is not current and the requirement asks for review, never PASS.
    [Fact]
    [Trait("Requirement", "STCW-01")]
    [Trait("Requirement", "NP-02")]
    public void A_verified_document_counts_only_while_the_appointment_of_its_verifier_holds()
    {
        var row = Row("FICTIONAL-COC"); row.State = PersonCredentialStates.Verified; row.ExpiryDate = new DateOnly(2030, 1, 1);
        var current = PersonCredentialFacts.Fact(row, null, new HashSet<Guid> { row.Id });
        Assert.Equal(("Verified", true), (current.AssertionState, current.AssertionCurrent));
        var lapsed = PersonCredentialFacts.Fact(row, null, new HashSet<Guid>());
        Assert.Equal(("Verified", false), (lapsed.AssertionState, lapsed.AssertionCurrent));
        Assert.Equal("VERIFICATION_NOT_CURRENT", CrewEligibilityPolicy.CredentialStatus(lapsed, new DateOnly(2027, 1, 1)));
        // A submitted or rejected document never becomes current through the set.
        row.State = PersonCredentialStates.Submitted;
        Assert.False(PersonCredentialFacts.Fact(row, null, new HashSet<Guid> { row.Id }).AssertionCurrent);
    }
}
