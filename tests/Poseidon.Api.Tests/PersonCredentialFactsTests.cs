using Poseidon.Api;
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
        Assert.False(PersonCredentialFacts.Fact(Row("FICTIONAL-BST"), catalog).EndorsementRequired);
    }
}
