namespace Poseidon.Domain;

// NP-01/02 safety QA7, finding 3: two accounts belong to one person when they are the same account or when the sets of persons they were ever linked to
// (approved links, ended ones too) meet. The sets are compared directly, account against account: no representative is chosen per group, so the answer does
// not depend on the order of the accounts or on a chain of links through a third account. A decider is one of the involved persons when the decider's persons
// meet the union of the persons of the involved accounts (equivalently: any involved account is the same person as the decider).
public static class PersonIdentity
{
    // persons: account -> the persons of its approved links. An account without a link has no person and is the same person only as itself.
    public static bool Same(Guid a, Guid b, ILookup<Guid, Guid> persons) => a == b || persons[a].Intersect(persons[b]).Any();

    public static bool Any(Guid decider, IEnumerable<Guid> involved, ILookup<Guid, Guid> persons)
    {
        var mine = persons[decider].ToHashSet();
        return involved.Any(i => i == decider || persons[i].Any(mine.Contains));
    }

    // The account list in which every account of the decider's person stands as the decider (the form the policies that compare accounts use).
    public static Guid[] Toward(Guid decider, IEnumerable<Guid> others, ILookup<Guid, Guid> persons) => [.. others.Select(o => Same(o, decider, persons) ? decider : o).Distinct()];
}
