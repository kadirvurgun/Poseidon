using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT 23.12 integration decision on person documents (STCW-01 with the NP-02 rules): a Verified person document counts as a current verification only when
// (1) the CredentialVerification appointment recorded with the decision is still provisioned and valid for the same human verifier, and (2) safety QA8: the
// verifier and every declarer are distinct persons resolved by approved HR links and the verifier is not the holder. PersonCredentialFacts.AuthorizedAsync is
// the one check that the eligibility evaluator and every person document reader use. FICTIONAL content and synthetic accounts only.
public sealed partial class DirectoryWorkspaceTests
{
    private async Task<Guid> SyntheticPerson()
    {
        await using var db = Db(); var id = Guid.NewGuid();
        db.Persons.Add(new() { TenantId = SeedVessel.TenantId, Id = id, Provenance = "SyntheticUnverified" }); await db.SaveChangesAsync(Ct); return id;
    }
    // An approved, ended HR link of an account to a person: it resolves the account to that person (PersonAccounts), and decides nothing by itself.
    private async Task LinkAccount(Guid account, Guid person)
    {
        await using var db = Db(); var now = DateTimeOffset.UtcNow; var employment = Guid.NewGuid();
        db.Employments.Add(new() { TenantId = SeedVessel.TenantId, Id = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId, EmployeeNo = "SYN-" + employment.ToString("N")[..8],
            EmploymentType = "Employee", StartAt = now.AddDays(-30), CreatedBy = "synthetic-test", CreatedAt = now });
        db.HrPersonAccounts.Add(new() { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId, AccountId = account,
            State = "Ended", Authors = [HrPrecondition], CreatedBy = "synthetic-test", CreatedAt = now, ApprovedBy = "synthetic-approver", ApprovedAt = now, EndedBy = "synthetic-approver", EndedAt = now });
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    [Trait("Requirement", "STCW-01")]
    [Trait("Requirement", "NP-02")]
    public async Task A_verified_person_document_counts_only_with_a_held_appointment_and_distinct_linked_persons()
    {
        var now = DateTimeOffset.UtcNow; var role = Guid.NewGuid();
        CrewAuthority Appointment(DateTimeOffset until) => new(Guid.NewGuid(), SeedVessel.Id, CrewAuthorityResolver.CredentialVerification, role, "Crewing", "FICTIONAL synthetic appointment", now.AddDays(-1), until);
        var holder = await SyntheticPerson(); var declarerPerson = await SyntheticPerson(); var verifierPerson = await SyntheticPerson();
        Guid declarer = Guid.NewGuid(), verifier = Guid.NewGuid(), secondAccount = Guid.NewGuid(), unlinked = Guid.NewGuid(), holderAccount = Guid.NewGuid(), lapsedVerifier = Guid.NewGuid();
        await LinkAccount(declarer, declarerPerson); await LinkAccount(verifier, verifierPerson); await LinkAccount(secondAccount, declarerPerson); await LinkAccount(holderAccount, holder);
        var lapsedPerson = await SyntheticPerson(); await LinkAccount(lapsedVerifier, lapsedPerson);
        CrewAuthority held = Appointment(now.AddDays(30)), second = Appointment(now.AddDays(30)), loose = Appointment(now.AddDays(30)), own = Appointment(now.AddDays(30)), ended = Appointment(now.AddMinutes(1));
        Membership Member(Guid actor, CrewAuthority a) => new Membership("FICTIONAL-issuer", actor.ToString("D"), actor, SeedVessel.TenantId, []) { ActorKind = "Human", CrewAuthorities = [a] };
        var settings = new FederationSettings { Memberships = [Member(verifier, held), Member(secondAccount, second), Member(unlinked, loose), Member(holderAccount, own), Member(lapsedVerifier, ended)] };

        var passes = await VerifiedPersonCredential(holder, declarer, verifier, held);
        var samePerson = await VerifiedPersonCredential(holder, declarer, secondAccount, second);      // the declarer's person verifies with a second account
        var unlinkedVerifier = await VerifiedPersonCredential(holder, declarer, unlinked, loose);      // HR never linked the verifier's account
        var unlinkedDeclarer = await VerifiedPersonCredential(holder, Guid.NewGuid(), verifier, held); // HR never linked the declarer's account
        var holderVerifies = await VerifiedPersonCredential(holder, declarer, holderAccount, own);     // the holder verifies the own document
        var lapses = await VerifiedPersonCredential(holder, declarer, lapsedVerifier, ended);          // the appointment of the verifier ends
        var noAppointment = await VerifiedPersonCredential(holder, declarer, verifier, null);          // recorded before the appointment was kept: UNKNOWN

        await using var db = Db();
        var rows = await db.PersonCredentials.AsNoTracking().Where(c => c.PersonId == holder).ToArrayAsync(Ct);
        // Both sides ordered: the ids are random Guids, so the creation order [passes, lapses] is not their sort order (half the runs failed on order alone).
        Assert.Equal(new[] { passes, lapses }.Order(), (await PersonCredentialFacts.AuthorizedAsync(db, settings, rows, now, Ct)).Order());
        var later = await PersonCredentialFacts.AuthorizedAsync(db, settings, rows, now.AddMinutes(2), Ct);
        Assert.Equal([passes], later);
        // The appointment taken away from the settings also ends the verification.
        Assert.Empty(await PersonCredentialFacts.AuthorizedAsync(db, new FederationSettings(), rows, now, Ct));
        // The readers show it: the fact stays Verified but not current, so the requirement asks for review, never PASS.
        var facts = await PersonCredentialFacts.ReadAsync(db, settings, holder, now.AddMinutes(2), Ct);
        Assert.True(facts.Single(f => f.Id == passes).AssertionCurrent);
        Assert.All(facts.Where(f => f.Id != passes), f => Assert.Equal(("Verified", false), (f.AssertionState, f.AssertionCurrent)));
        Assert.Contains(new[] { samePerson, unlinkedVerifier, unlinkedDeclarer, holderVerifies, noAppointment }, id => facts.Any(f => f.Id == id));
    }
}
