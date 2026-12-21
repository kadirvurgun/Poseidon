using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-01/02 safety QA7, finding 3: person sets are compared directly; no representative per group, so the order of accounts never changes the answer.
[Trait("Requirement", "NP-01")]
[Trait("Requirement", "NP-02")]
public sealed class PersonIdentityTests
{
    private static ILookup<Guid, Guid> Links(params (Guid Account, Guid Person)[] links) => links.ToLookup(l => l.Account, l => l.Person);

    // QA7 repro: links Y-P2, Z-P1, X-P1 (ended, still counts), X-P2. P1 decides through Z on work written by X and Y: X is P1 too, so Z is one of the involved persons.
    [Fact]
    public void The_qa7_repro_is_the_same_person_in_every_order_of_the_accounts()
    {
        Guid p1 = Guid.NewGuid(), p2 = Guid.NewGuid();
        var orders = new[] { "XYZ", "XZY", "YXZ", "YZX", "ZXY", "ZYX" };
        foreach (var order in orders)
        {
            // Account ids chosen so that their sort order is the permutation under test.
            var ids = order.Select((c, i) => (c, Id: new Guid(i + 1, 0, 0, new byte[8]))).ToDictionary(x => x.c, x => x.Id);
            Guid x = ids['X'], y = ids['Y'], z = ids['Z'];
            var persons = Links((y, p2), (z, p1), (x, p1), (x, p2));
            Assert.True(PersonIdentity.Any(z, [x, y], persons), order);
            Assert.True(PersonIdentity.Any(z, [y, x], persons), order);
            Assert.True(PersonIdentity.Any(z, [x], persons), order);
            // Without X only P2 wrote: Z (P1) is another person.
            Assert.False(PersonIdentity.Any(z, [y], persons), order);
            Assert.True(PersonIdentity.Same(x, z, persons)); Assert.True(PersonIdentity.Same(z, x, persons)); Assert.False(PersonIdentity.Same(y, z, persons));
            Assert.Equal([z, y], PersonIdentity.Toward(z, [x, y], persons));
        }
    }

    [Fact]
    public void Unlinked_accounts_are_only_themselves_and_shared_persons_are_symmetric()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), p = Guid.NewGuid(), q = Guid.NewGuid();
        var none = Links();
        Assert.True(PersonIdentity.Same(a, a, none)); Assert.False(PersonIdentity.Same(a, b, none));
        Assert.True(PersonIdentity.Any(a, [b, a], none)); Assert.False(PersonIdentity.Any(a, [b, c], none)); Assert.False(PersonIdentity.Any(a, [], none));
        var linked = Links((a, p), (b, p), (c, q));
        Assert.Equal(PersonIdentity.Same(a, b, linked), PersonIdentity.Same(b, a, linked)); Assert.True(PersonIdentity.Same(a, b, linked));
        Assert.False(PersonIdentity.Same(a, c, linked)); Assert.False(PersonIdentity.Any(c, [a, b], linked)); Assert.True(PersonIdentity.Any(b, [c, a], linked));
    }

    // A chain through a third account is not the same person: A-P, B-P and B-Q, C-Q. A and C share no person.
    [Fact]
    public void A_chain_of_links_through_a_third_account_is_no_shared_person()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), p = Guid.NewGuid(), q = Guid.NewGuid();
        var persons = Links((a, p), (b, p), (b, q), (c, q));
        Assert.False(PersonIdentity.Same(a, c, persons)); Assert.True(PersonIdentity.Same(a, b, persons)); Assert.True(PersonIdentity.Same(b, c, persons));
        Assert.True(PersonIdentity.Any(b, [a], persons)); Assert.True(PersonIdentity.Any(b, [c], persons)); Assert.False(PersonIdentity.Any(a, [c], persons));
    }

    // The defect rule takes the person relation: an assessment by a second account of a writer never settles a lowered criticality.
    [Fact]
    public void A_lowered_defect_is_settled_only_by_an_assessor_who_shares_no_person_with_a_writer()
    {
        Guid writer = Guid.NewGuid(), second = Guid.NewGuid(), other = Guid.NewGuid(), p = Guid.NewGuid(), q = Guid.NewGuid();
        var persons = Links((writer, p), (second, p), (other, q));
        bool Same(Guid a, Guid b) => PersonIdentity.Same(a, b, persons);
        DefectCriticalityStep[] lowered = [new(1, writer, "Critical"), new(2, writer, "Low")];
        Assert.True(DefectLifecyclePolicy.Lowered(lowered, [new(2, second, "Low")], Same));
        Assert.False(DefectLifecyclePolicy.Lowered(lowered, [new(2, second, "Low")])); // accounts alone would settle it
        Assert.False(DefectLifecyclePolicy.Lowered(lowered, [new(2, other, "Low")], Same));
    }
}
