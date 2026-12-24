using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// REST-BACKEND-20261224 (NP-04 open item, MLC 2006 Standard A2.3.12 "the master, or a person authorized by the master") on the actual host and real
// PostgreSQL: the currently appointed Master authorizes a person on board for a window; the delegate signs on behalf of the master; nobody signs as master
// without an own appointment or a current authorization of a master who still holds the appointment; revocation; database guards; audit before/after.
public sealed partial class DirectoryWorkspaceTests
{
    // HR precondition played by the test: a FICTIONAL person on board the seed vessel in a position, linked (active, approved) to the account.
    private async Task<(Guid Person, Guid Assignment, string Position)> OnBoard(Guid account, DateOnly? to = null)
    {
        await using var db = Db(); var tenant = SeedVessel.TenantId; var now = DateTimeOffset.UtcNow; var person = Guid.NewGuid(); var code = "RB-" + person.ToString("N")[..8];
        db.Persons.Add(new() { TenantId = tenant, Id = person, Provenance = "SyntheticUnverified" }); await db.SaveChangesAsync(Ct);
        var company = await db.Vessels.Where(v => v.Id == SeedVessel.Id).Select(v => v.CompanyId).SingleAsync(Ct); var employment = Guid.NewGuid();
        db.Employments.Add(new() { TenantId = tenant, Id = employment, PersonId = person, LegalEntityId = company, EmployeeNo = "SYN-" + employment.ToString("N")[..8],
            EmploymentType = "Employee", StartAt = now.AddDays(-60), CreatedBy = "synthetic-test", CreatedAt = now });
        var position = new CrewPosition { TenantId = tenant, Id = Guid.NewGuid(), VesselId = SeedVessel.Id, Code = code, Rank = "Officer", Provenance = "SyntheticUnverified" };
        db.CrewPositions.Add(position); await db.SaveChangesAsync(Ct);
        db.HrPersonAccounts.Add(new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = person, LegalEntityId = company, AccountId = account,
            State = "Active", Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = now, ApprovedBy = "synthetic-approver", ApprovedAt = now });
        var duty = new CrewAssignment { TenantId = tenant, Id = Guid.NewGuid(), VesselId = SeedVessel.Id, PersonId = person, PositionId = position.Id,
            From = DateOnly.FromDateTime(now.UtcDateTime).AddDays(-90), To = to, Provenance = "UserDeclaredUnverified" };
        db.CrewAssignments.Add(duty); db.CrewAssignmentRevisions.Add(duty.Snapshot(now)); await db.SaveChangesAsync(Ct);
        return (person, duty.Id, code);
    }

    [Fact]
    [Trait("Requirement", "REST-BACKEND-20261224")]
    public async Task The_master_authorizes_a_person_on_board_who_signs_on_behalf_of_the_master_and_nobody_signs_as_master_without_an_appointment_or_a_current_authorization()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host);
        Guid seafarer = Guid.NewGuid(), master = Guid.NewGuid(), mate = Guid.NewGuid(), stranger = Guid.NewGuid(), leaver = Guid.NewGuid();
        var settings = host.Services.GetRequiredService<FederationSettings>(); var others = settings.Memberships.Skip(1).ToArray();
        var appointment = CrewGrant(CrewAuthorityResolver.SafeManningDecision, "Master");
        var ended = appointment with { ValidFrom = DateTimeOffset.UtcNow.AddDays(-3), ValidUntil = DateTimeOffset.UtcNow.AddMinutes(-1) };
        // The signed-in actor is Memberships[0]; the master's own membership stays provisioned beside it (with its current or ended appointment).
        async Task As(Guid actor, CrewAuthority[] appointments, CrewAuthority[]? masterHolds = null)
        {
            CrewPlanningActor(host.Services, actor, CrewPlanningAll); var me = settings.Memberships[0] with { CrewAuthorities = appointments };
            settings.Memberships = masterHolds == null ? [me, .. others] : [me, me with { Subject = "rest-backend-master", ActorId = master, CrewAuthorities = masterHolds }, .. others];
            await Token(client);
        }
        await LinkToSeedPerson(seafarer);
        var (masterPerson, masterAssignment, _) = await OnBoard(master);
        var (matePerson, mateAssignment, matePosition) = await OnBoard(mate);
        await OnBoard(stranger);
        var (_, leaverAssignment, _) = await OnBoard(leaver, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5));
        var today = DateOnly.FromDateTime(DateTime.UtcNow); var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-1); var monthText = month.ToString("yyyy-MM");
        var start = CrewRestRecordPolicy.MonthStart(month); var end = CrewRestRecordPolicy.MonthEnd(month); var path = CrewBase + "/work-rest";
        var grid = Enumerable.Repeat(new string('R', 12) + new string('W', 12) + new string('R', 12) + new string('W', 12), CrewRestRecordPolicy.Days(month)).ToArray();
        var ledger = new DutyLedgerCommand(Guid.NewGuid(), null, SeedVessel.Id, start, end, CrewRestRecordPolicy.Segments(month, grid, end), "FICTIONAL-MONTH-SHEET");
        var monthPath = $"{path}/months?assignmentId={SeedVessel.Id}&month={monthText}"; var signPath = $"{path}/ledgers/{ledger.Id}/signatures";

        await As(seafarer, []);
        var saved = await Accepted(client, path + "/ledgers", ledger);
        saved = await Accepted(client, $"{path}/ledgers/{ledger.Id}/state", new CrewPlanningStateCommand(saved.Version, "SUBMIT", null));
        await As(master, [appointment]);
        saved = await Accepted(client, $"{path}/ledgers/{ledger.Id}/state", new CrewPlanningStateCommand(saved.Version, "VERIFY", null));
        Assert.True((await Read<CrewRestAuthorizationList>(client, path + "/authorizations")).CanAuthorize);
        Assert.True((await Read<CrewRestMonthView>(client, monthPath)) is { CanAuthorize: true, SignAsDelegate: false });

        // The master never authorizes themself, and the window is bounded (never in the past, at most 184 days).
        var now = DateTimeOffset.UtcNow; var grant = new CrewRestAuthorizationCommand(Guid.NewGuid(), mateAssignment, now, now.AddDays(30), "FICTIONAL master ashore for a medical check");
        Assert.Contains(CrewRestAuthorizationPolicy.SelfAuthorization, await Refused(client, path + "/authorizations", grant with { DelegateAssignmentId = masterAssignment }, HttpStatusCode.Forbidden));
        Assert.Contains("validation_failed", await Refused(client, path + "/authorizations", grant with { ValidTo = now.AddDays(CrewRestAuthorizationPolicy.MaximumDays + 1) }, HttpStatusCode.BadRequest));
        Assert.Contains("validation_failed", await Refused(client, path + "/authorizations", grant with { ValidFrom = now.AddDays(-2), ValidTo = now.AddDays(-1) }, HttpStatusCode.BadRequest));
        Assert.Contains("validation_failed", await Refused(client, path + "/authorizations", grant with { Reason = "x" }, HttpStatusCode.BadRequest));
        // QA REST-BACKEND: the window never outlasts the delegate's time on board.
        Assert.Contains("period_outside_assignment", await Refused(client, path + "/authorizations", grant with { Id = Guid.NewGuid(), DelegateAssignmentId = leaverAssignment }, HttpStatusCode.BadRequest));
        await using (var db = Db()) Assert.False(await db.CrewRestSigningAuthorizations.AnyAsync(a => a.VesselId == SeedVessel.Id, Ct));
        var granted = await Accepted(client, path + "/authorizations", grant);

        // Nobody without an appointment or an authorization signs, grants or revokes: another person on board, or a person with a Master duty of another scope.
        foreach (var lacking in new[] { Array.Empty<CrewAuthority>(), [CrewGrant(CrewAuthorityResolver.CredentialVerification, "Master")], [CrewGrant(CrewAuthorityResolver.SafeManningDecision, "DPA")] })
        {
            await As(stranger, lacking, [appointment]);
            Assert.False((await Read<CrewRestMonthView>(client, monthPath)).CanSignAsMaster);
            Assert.Contains(CrewRestRecordEndpoints.MasterAppointmentRequired, await Refused(client, signPath, new CrewRestSignCommand(saved.Version, CrewRestRecordPolicy.Master), HttpStatusCode.Forbidden));
            Assert.Contains(CrewRestRecordEndpoints.MasterAppointmentRequired, await Refused(client, path + "/authorizations", grant with { Id = Guid.NewGuid() }, HttpStatusCode.Forbidden));
            Assert.Contains(CrewRestRecordEndpoints.MasterAppointmentRequired, await Refused(client, $"{path}/authorizations/{grant.Id}/revoke", new CrewRestAuthorizationRevokeCommand(granted.Version, "FICTIONAL revoke"), HttpStatusCode.Forbidden));
        }
        // The delegate does not grant further or revoke the own authorization; reason and grantor stay hidden from a person not involved.
        await As(stranger, [], [appointment]);
        Assert.Null((await Read<CrewRestAuthorizationList>(client, path + "/authorizations")).Items.Single(a => a.Id == grant.Id).Reason);
        await As(mate, [], [appointment]);
        var list = await Read<CrewRestAuthorizationList>(client, path + "/authorizations");
        Assert.True(list.Items.Single(a => a.Id == grant.Id) is { ForYou: true, State: CrewRestAuthorizationPolicy.Active, CanRevoke: false, Reason: not null }); Assert.False(list.CanAuthorize);
        Assert.Equal(matePosition, list.Items.Single(a => a.Id == grant.Id).DelegatePositionCode);
        Assert.Contains(CrewRestRecordEndpoints.MasterAppointmentRequired, await Refused(client, path + "/authorizations", grant with { Id = Guid.NewGuid(), DelegateAssignmentId = masterAssignment }, HttpStatusCode.Forbidden));

        // The master has left the post: the delegate can no longer sign on behalf of that master.
        await As(mate, [], [ended]);
        Assert.False((await Read<CrewRestMonthView>(client, monthPath)).CanSignAsMaster);
        Assert.Contains(CrewRestRecordEndpoints.MasterAppointmentRequired, await Refused(client, signPath, new CrewRestSignCommand(saved.Version, CrewRestRecordPolicy.Master), HttpStatusCode.Forbidden));

        // The delegate signs on behalf of the master: the signature names the delegate, the authorization and the granting appointment.
        await As(mate, [], [appointment]);
        Assert.True((await Read<CrewRestMonthView>(client, monthPath)) is { CanSignAsMaster: true, SignAsDelegate: true, CanAuthorize: false, CanSignAsSeafarer: false });
        var signed = await Accepted(client, signPath, new CrewRestSignCommand(saved.Version, CrewRestRecordPolicy.Master));
        var shown = (await Read<CrewRestMonthView>(client, monthPath)).Signatures.Single(s => s.Role == CrewRestRecordPolicy.Master && s.Current);
        Assert.True(shown is { SignerIsYou: true, AppointmentCurrent: true, AuthorizationCurrent: true }); Assert.Equal((appointment.Id, grant.Id, matePosition), (shown.AuthorityId, shown.DelegationId, shown.OnBehalfPosition));
        await using (var db = Db())
        {
            var row = await db.CrewRestSignatures.AsNoTracking().SingleAsync(s => s.LedgerId == ledger.Id && s.Role == CrewRestRecordPolicy.Master, Ct);
            Assert.Equal((mate, matePerson, grant.Id, appointment.Id, appointment.RoleId), (row.ActorId, row.SignerPersonId, row.DelegationId, row.AuthorityId, row.AuthorityRoleId));
            var authorization = await db.CrewRestSigningAuthorizations.AsNoTracking().SingleAsync(a => a.Id == grant.Id, Ct);
            Assert.Equal((master, masterPerson, appointment.Id, authorization.GrantorAuthorityHash), (authorization.GrantorActorId, authorization.GrantorPersonId, authorization.GrantorAuthorityId, row.AuthorityHash));
        }
        using (var csv = await client.GetAsync($"/api/v1/{path}/ledgers/{ledger.Id}/export?format=csv", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, csv.StatusCode); var text = await csv.Content.ReadAsStringAsync(Ct);
            Assert.Contains("on behalf of the master: " + matePosition, text); Assert.DoesNotContain("FICTIONAL master ashore", text);
        }

        // QA REST-BACKEND: the master's own record is never endorsed through the master's delegate (application and database).
        var own = new DutyLedgerCommand(Guid.NewGuid(), null, masterAssignment, start, end, CrewRestRecordPolicy.Segments(month, grid, end), "FICTIONAL-MASTER-MONTH");
        await As(master, [appointment]);
        var ownSaved = await Accepted(client, path + "/ledgers", own);
        ownSaved = await Accepted(client, $"{path}/ledgers/{own.Id}/state", new CrewPlanningStateCommand(ownSaved.Version, "SUBMIT", null));
        await As(stranger, [], [appointment]);
        ownSaved = await Accepted(client, $"{path}/ledgers/{own.Id}/state", new CrewPlanningStateCommand(ownSaved.Version, "VERIFY", null));
        await As(mate, [], [appointment]);
        Assert.False((await Read<CrewRestMonthView>(client, $"{path}/months?assignmentId={masterAssignment}&month={monthText}")).CanSignAsMaster);
        Assert.Contains("separation_of_duties", await Refused(client, $"{path}/ledgers/{own.Id}/signatures", new CrewRestSignCommand(ownSaved.Version, CrewRestRecordPolicy.Master), HttpStatusCode.Forbidden));
        await using (var raw = Db())
        {
            var forged = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlAsync($"""INSERT INTO crew."RestSignatures" ("TenantId","Id","VesselId","LedgerId","ContentRevision","Role","ActorId","SignerPersonId","SignedAt","AuthorityId","AuthorityRoleId","AuthorityHash","DelegationId") SELECT "TenantId",{Guid.NewGuid()},"VesselId",{own.Id},"ContentRevision","Role","ActorId","SignerPersonId","SignedAt","AuthorityId","AuthorityRoleId","AuthorityHash","DelegationId" FROM crew."RestSignatures" WHERE "LedgerId"={ledger.Id} AND "Role"='MASTER'""", Ct));
            Assert.Contains(CrewRestRecordEndpoints.MasterAppointmentRequired, forged.MessageText);
        }

        // Revocation by the master: once, with the current version; the signature already given stays valid with a visible note.
        await As(master, [appointment]);
        Assert.Contains("version_conflict", await Refused(client, $"{path}/authorizations/{grant.Id}/revoke", new CrewRestAuthorizationRevokeCommand(granted.Version + 1, "FICTIONAL master back on board"), HttpStatusCode.Conflict));
        var revoked = await Accepted(client, $"{path}/authorizations/{grant.Id}/revoke", new CrewRestAuthorizationRevokeCommand(granted.Version, "FICTIONAL master back on board"));
        Assert.Contains("invalid_transition", await Refused(client, $"{path}/authorizations/{grant.Id}/revoke", new CrewRestAuthorizationRevokeCommand(revoked.Version, "FICTIONAL again"), HttpStatusCode.Conflict));
        Assert.True((await Read<CrewRestMonthView>(client, monthPath)).Signatures.Single(s => s.Role == CrewRestRecordPolicy.Master && s.Current) is { AuthorizationCurrent: false, DelegationId: not null });
        await As(mate, [], [appointment]);
        Assert.False((await Read<CrewRestMonthView>(client, monthPath)).CanSignAsMaster);
        Assert.Equal(CrewRestAuthorizationPolicy.Revoked, (await Read<CrewRestAuthorizationList>(client, path + "/authorizations")).Items.Single(a => a.Id == grant.Id).State);

        // Below the application: no self-authorization, the grant never changes, a revocation is not undone, nothing is deleted, and a signature on behalf of
        // the master outside a current authorization (or naming another appointment) is refused.
        await using (var raw = Db())
        {
            var self = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlAsync($"""INSERT INTO crew."RestSigningAuthorizations" ("TenantId","Id","VesselId","DelegatePersonId","DelegateAssignmentId","DelegatePositionCode","GrantorActorId","GrantorPersonId","GrantorAuthorityId","GrantorAuthorityRoleId","GrantorAuthorityHash","Reason","ValidFrom","ValidTo","GrantedAt","Revision") SELECT "TenantId",{Guid.NewGuid()},"VesselId",{masterPerson},{masterAssignment},NULL,"GrantorActorId","GrantorPersonId","GrantorAuthorityId","GrantorAuthorityRoleId","GrantorAuthorityHash","Reason",now(),now()+interval '1 day',now(),1 FROM crew."RestSigningAuthorizations" WHERE "Id"={grant.Id}""", Ct));
            Assert.Contains(CrewRestAuthorizationPolicy.SelfAuthorization, self.MessageText);
            Assert.Contains("invalid_transition", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlAsync($"""UPDATE crew."RestSigningAuthorizations" SET "RevokedAt"=NULL,"RevokedBy"=NULL,"RevokeReason"=NULL,"Revision"="Revision"+1 WHERE "Id"={grant.Id}""", Ct))).MessageText);
            Assert.Contains("rest_signing_authorization_is_kept", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlAsync($"""DELETE FROM crew."RestSigningAuthorizations" WHERE "Id"={grant.Id}""", Ct))).MessageText);
            var late = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlAsync($"""INSERT INTO crew."RestSignatures" ("TenantId","Id","VesselId","LedgerId","ContentRevision","Role","ActorId","SignerPersonId","SignedAt","AuthorityId","AuthorityRoleId","AuthorityHash","DelegationId") SELECT "TenantId",{Guid.NewGuid()},"VesselId","LedgerId","ContentRevision"+1000,'MASTER',"ActorId","SignerPersonId",now()+interval '1 hour',"AuthorityId","AuthorityRoleId","AuthorityHash","DelegationId" FROM crew."RestSignatures" WHERE "LedgerId"={ledger.Id} AND "Role"='MASTER'""", Ct));
            Assert.Contains(CrewRestRecordEndpoints.MasterAppointmentRequired, late.MessageText);
            var other = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlAsync($"""INSERT INTO crew."RestSignatures" ("TenantId","Id","VesselId","LedgerId","ContentRevision","Role","ActorId","SignerPersonId","SignedAt","AuthorityId","AuthorityRoleId","AuthorityHash","DelegationId") SELECT "TenantId",{Guid.NewGuid()},"VesselId","LedgerId","ContentRevision"+1000,'MASTER',"ActorId","SignerPersonId","SignedAt",{Guid.NewGuid()},"AuthorityRoleId","AuthorityHash","DelegationId" FROM crew."RestSignatures" WHERE "LedgerId"={ledger.Id} AND "Role"='MASTER'""", Ct));
            Assert.Contains(CrewRestRecordEndpoints.MasterAppointmentRequired, other.MessageText);
        }
        // The EF path refuses any change of the grant too.
        await using (var db = Db())
        {
            var row = await db.CrewRestSigningAuthorizations.SingleAsync(a => a.Id == grant.Id, Ct); row.Reason = "FICTIONAL changed";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        }
        // Audit: grant (before none, after 1) and revocation (1 -> 2), names the appointment id only; never the reason or a person.
        await using (var audit = Db())
        {
            var rows = await audit.AuditEvents.AsNoTracking().Where(e => e.EntityType == "CrewRestSigningAuthorization" && e.ResourceId == grant.Id).ToArrayAsync(Ct);
            Assert.Contains(rows, e => e.BeforeRevision == null && e.AfterRevision == 1); Assert.Contains(rows, e => e.BeforeRevision == 1 && e.AfterRevision == 2);
            Assert.All(rows, e => Assert.DoesNotContain("FICTIONAL", e.ChangeSummary ?? "")); Assert.All(rows, e => Assert.DoesNotContain(matePerson.ToString("D"), e.ChangeSummary ?? ""));
            Assert.Contains(rows, e => (e.ChangeSummary ?? "").Contains(appointment.Id.ToString("D"), StringComparison.Ordinal));
            var signature = await audit.AuditEvents.AsNoTracking().Where(e => e.EntityType == "CrewRestSignature" && e.ResourceId == ledger.Id).Select(e => e.ChangeSummary ?? "").ToArrayAsync(Ct);
            Assert.Contains(signature, r => r.Contains(grant.Id.ToString("D"), StringComparison.Ordinal));
        }
        // A vessel outside the reader's scope is not found.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/vessels/{Guid.NewGuid()}/crew/work-rest/authorizations", Ct)).StatusCode);
        _ = signed;
    }
}
