using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-04 monthly rest-hour record on the actual host and real PostgreSQL (Integration via DirectoryWorkspaceTests): month grid read, signatures of the seafarer and
// the master, edit after signature, A2.3.14 exception by a second person, breach list and the audited CSV/PDF copies.
public sealed partial class DirectoryWorkspaceTests
{
    // HR precondition played by the test: the account is linked (active, approved) to the person of the seed assignment, so it is that seafarer.
    private async Task LinkToSeedPerson(Guid account)
    {
        await using var db = Db(); var now = DateTimeOffset.UtcNow; var employment = Guid.NewGuid();
        var company = await db.Vessels.Where(v => v.Id == SeedVessel.Id).Select(v => v.CompanyId).SingleAsync(Ct);
        db.Employments.Add(new() { TenantId = SeedVessel.TenantId, Id = employment, PersonId = SeedVessel.Id, LegalEntityId = company, EmployeeNo = "SYN-" + employment.ToString("N")[..8],
            EmploymentType = "Employee", StartAt = now.AddDays(-60), CreatedBy = "synthetic-test", CreatedAt = now });
        db.HrPersonAccounts.Add(new() { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = SeedVessel.Id, LegalEntityId = company, AccountId = account,
            State = "Active", Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = now, ApprovedBy = "synthetic-approver", ApprovedAt = now });
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task Monthly_rest_record_is_signed_by_the_seafarer_and_the_master_and_an_edit_opens_a_new_revision()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); Guid seafarer = Guid.NewGuid(), master = Guid.NewGuid(), office = Guid.NewGuid();
        // NP-04: the crew appointments of the actor are server-provisioned on the membership; only a current Master appointment for this vessel signs as master.
        async Task As(Guid actor, params CrewAuthority[] appointments) {
            CrewPlanningActor(host.Services, actor, CrewPlanningAll); var settings = host.Services.GetRequiredService<FederationSettings>();
            settings.Memberships[0] = settings.Memberships[0] with { CrewAuthorities = appointments }; await Token(client);
        }
        var masterAppointment = CrewGrant(CrewAuthorityResolver.SafeManningDecision, "Master");
        var ended = masterAppointment with { ValidFrom = DateTimeOffset.UtcNow.AddDays(-3), ValidUntil = DateTimeOffset.UtcNow.AddMinutes(-1) };
        await LinkToSeedPerson(seafarer);
        var today = DateOnly.FromDateTime(DateTime.UtcNow); var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-1); var monthText = month.ToString("yyyy-MM");
        var start = CrewRestRecordPolicy.MonthStart(month); var end = CrewRestRecordPolicy.MonthEnd(month); var path = CrewBase + "/work-rest";
        var sixSix = new string('R', 12) + new string('W', 12) + new string('R', 12) + new string('W', 12);
        var grid = Enumerable.Repeat(sixSix, CrewRestRecordPolicy.Days(month)).ToArray();
        var ledger = new DutyLedgerCommand(Guid.NewGuid(), null, SeedVessel.Id, start, end, CrewRestRecordPolicy.Segments(month, grid, end), "FICTIONAL-MONTH-SHEET");

        // The seafarer enters the own month and submits it; somebody else verifies it.
        await As(seafarer);
        var saved = await Accepted(client, path + "/ledgers", ledger);
        saved = await Accepted(client, $"{path}/ledgers/{ledger.Id}/state", new CrewPlanningStateCommand(saved.Version, "SUBMIT", null));
        await As(master, masterAppointment);
        Assert.Contains("invalid_transition", await Refused(client, $"{path}/ledgers/{ledger.Id}/signatures", new CrewRestSignCommand(saved.Version, CrewRestRecordPolicy.Master), HttpStatusCode.Conflict));
        saved = await Accepted(client, $"{path}/ledgers/{ledger.Id}/state", new CrewPlanningStateCommand(saved.Version, "VERIFY", null));

        // Without a current Master appointment (none, another duty or an ended one) the master cannot sign.
        // QA NP-04: also a Master appointment of another vessel, one that starts later, one for another role context, and a Master duty given only to
        // verify credentials (not the vessel's command appointment).
        var elsewhere = masterAppointment with { Id = Guid.NewGuid(), VesselId = Guid.NewGuid() };
        var later = masterAppointment with { Id = Guid.NewGuid(), ValidFrom = DateTimeOffset.UtcNow.AddHours(1) };
        var otherRole = masterAppointment with { Id = Guid.NewGuid(), RoleId = Guid.NewGuid() };
        var verifierOnly = CrewGrant(CrewAuthorityResolver.CredentialVerification, "Master");
        foreach (var lacking in new[] { Array.Empty<CrewAuthority>(), [CrewGrant(CrewAuthorityResolver.SafeManningDecision, "DPA")], [ended], [elsewhere], [later], [otherRole], [verifierOnly] })
        {
            await As(master, lacking);
            Assert.False((await Read<CrewRestMonthView>(client, $"{path}/months?assignmentId={SeedVessel.Id}&month={monthText}")).CanSignAsMaster);
            Assert.Contains(CrewRestRecordEndpoints.MasterAppointmentRequired, await Refused(client, $"{path}/ledgers/{ledger.Id}/signatures", new CrewRestSignCommand(saved.Version, CrewRestRecordPolicy.Master), HttpStatusCode.Forbidden));
        }
        await As(master, masterAppointment);
        var view = await Read<CrewRestMonthView>(client, $"{path}/months?assignmentId={SeedVessel.Id}&month={monthText}");
        Assert.Equal(grid, view.Grid); Assert.Equal(1, view.ContentRevision); Assert.True(view.CanSignAsMaster); Assert.False(view.CanSignAsSeafarer);
        Assert.Equal(CrewRestRecordPolicy.Days(month), view.Days.Length);
        // No approved company rule in this test: every day is UNKNOWN, never compliant.
        Assert.All(view.Days, d => Assert.Equal((CrewWorkRestStates.Unknown, CrewRestRulePolicy.NoRule), (d.State, d.Reason)));
        Assert.Equal(12 * 3600, view.Days[0].RestSeconds); Assert.Equal("REVIEW", view.RuleState); Assert.True(view.Aligned);

        // Master signs; the seafarer cannot sign as master, and the master cannot sign as the seafarer.
        var signed = await Accepted(client, $"{path}/ledgers/{ledger.Id}/signatures", new CrewRestSignCommand(saved.Version, CrewRestRecordPolicy.Master));
        Assert.Contains((await Read<CrewRestMonthView>(client, $"{path}/months?assignmentId={SeedVessel.Id}&month={monthText}")).Signatures,
            s => s.Role == CrewRestRecordPolicy.Master && s.Current && s.AuthorityId == masterAppointment.Id && s.AppointmentCurrent == true);
        Assert.Contains("already_signed", await Refused(client, $"{path}/ledgers/{ledger.Id}/signatures", new CrewRestSignCommand(saved.Version, CrewRestRecordPolicy.Master), HttpStatusCode.Conflict));
        Assert.Contains("separation_of_duties", await Refused(client, $"{path}/ledgers/{ledger.Id}/signatures", new CrewRestSignCommand(saved.Version, CrewRestRecordPolicy.Seafarer), HttpStatusCode.Forbidden));
        await As(seafarer);
        Assert.Contains("separation_of_duties", await Refused(client, $"{path}/ledgers/{ledger.Id}/signatures", new CrewRestSignCommand(saved.Version, CrewRestRecordPolicy.Master), HttpStatusCode.Forbidden));
        Assert.True((await Read<CrewRestMonthView>(client, $"{path}/months?assignmentId={SeedVessel.Id}&month={monthText}")).CanSignAsSeafarer);
        await Accepted(client, $"{path}/ledgers/{ledger.Id}/signatures", new CrewRestSignCommand(saved.Version, CrewRestRecordPolicy.Seafarer));
        view = await Read<CrewRestMonthView>(client, $"{path}/months?assignmentId={SeedVessel.Id}&month={monthText}");
        Assert.Equal(2, view.Signatures.Count(s => s.Current)); Assert.False(view.CanSignAsSeafarer);
        // The master signature names its appointment; the seafarer signature has none.
        // (AppointmentCurrent is judged on the signer's server-provisioned appointments; this test host holds one membership, now the seafarer's.)
        Assert.Contains(view.Signatures, s => s.Role == CrewRestRecordPolicy.Master && s.AuthorityId == masterAppointment.Id);
        Assert.Contains(view.Signatures, s => s.Role == CrewRestRecordPolicy.Seafarer && s.AuthorityId == null && s.AppointmentCurrent == null);
        await using (var db = Db())
        {
            var row = await db.CrewRestSignatures.AsNoTracking().SingleAsync(s => s.LedgerId == ledger.Id && s.Role == CrewRestRecordPolicy.Master, Ct);
            Assert.Equal((masterAppointment.Id, masterAppointment.RoleId), (row.AuthorityId, row.AuthorityRoleId)); Assert.Equal(64, row.AuthorityHash?.Length);
        }
        // A master signature without its appointment, and a seafarer signature with one, are refused also below the application (same row otherwise).
        await using (var raw = Db())
        {
            var masterRow = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlAsync($"""INSERT INTO crew."RestSignatures" ("TenantId","Id","VesselId","LedgerId","ContentRevision","Role","ActorId","SignerPersonId","SignedAt") SELECT "TenantId",{Guid.NewGuid()},"VesselId","LedgerId","ContentRevision"+1000,'MASTER',"ActorId","SignerPersonId","SignedAt" FROM crew."RestSignatures" WHERE "LedgerId"={ledger.Id} AND "Role"='MASTER'""", Ct));
            Assert.Contains(CrewRestRecordEndpoints.MasterAppointmentRequired, masterRow.MessageText);
            var seafarerRow = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlAsync($"""INSERT INTO crew."RestSignatures" ("TenantId","Id","VesselId","LedgerId","ContentRevision","Role","ActorId","SignerPersonId","SignedAt","AuthorityId") SELECT "TenantId",{Guid.NewGuid()},"VesselId","LedgerId","ContentRevision"+1000,'SEAFARER',"ActorId","SignerPersonId","SignedAt",{Guid.NewGuid()} FROM crew."RestSignatures" WHERE "LedgerId"={ledger.Id} AND "Role"='SEAFARER'""", Ct));
            Assert.Contains(CrewRestRecordEndpoints.MasterAppointmentRequired, seafarerRow.MessageText);
        }
        // The audit row of the master signature names the appointment (id only); the seafarer's names none.
        await using (var audit = Db())
        {
            var rows = await audit.AuditEvents.AsNoTracking().Where(e => e.EntityType == "CrewRestSignature" && e.ResourceId == ledger.Id).Select(e => e.ChangeSummary ?? "").ToArrayAsync(Ct);
            Assert.Contains(rows, r => r.Contains(masterAppointment.Id.ToString("D"), StringComparison.Ordinal));
            Assert.Equal(1, rows.Count(r => r.Contains(masterAppointment.Id.ToString("D"), StringComparison.Ordinal)));
        }

        // Audited copies.
        using (var csv = await client.GetAsync($"/api/v1/{path}/ledgers/{ledger.Id}/export?format=csv", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, csv.StatusCode); Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
            var text = await csv.Content.ReadAsStringAsync(Ct); Assert.Contains(sixSix, text); Assert.Contains("SIGNATURE", text);
        }
        using (var pdf = await client.GetAsync($"/api/v1/{path}/ledgers/{ledger.Id}/export?format=pdf", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, pdf.StatusCode); Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
            Assert.StartsWith("%PDF-1.4", System.Text.Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync(Ct)));
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/{path}/ledgers/{ledger.Id}/export?format=docx", Ct)).StatusCode);
        await using (var db = Db())
            Assert.True(await db.Database.SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM audit."SecurityEvents" WHERE "Action" = 'CrewRestRecordExport'""").SingleAsync(Ct) >= 2);

        // An edit after the signatures opens a new content revision: the old signatures stay in history but no longer count.
        var reopened = await Accepted(client, $"{path}/ledgers/{ledger.Id}/state", new CrewPlanningStateCommand(saved.Version, "REOPEN", "FICTIONAL correction of day 1"));
        grid[0] = new string('R', 14) + new string('W', 10) + new string('R', 12) + new string('W', 12);
        await Accepted(client, path + "/ledgers", ledger with { ExpectedVersion = reopened.Version, Segments = CrewRestRecordPolicy.Segments(month, grid, end) });
        view = await Read<CrewRestMonthView>(client, $"{path}/months?assignmentId={SeedVessel.Id}&month={monthText}");
        Assert.True(view.ContentRevision > 1); Assert.Equal(2, view.Signatures.Length); Assert.DoesNotContain(view.Signatures, s => s.Current); Assert.Equal(grid[0], view.Grid[0]);

        // Signatures are append-only, also below the application.
        await using (var raw = Db())
            await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlAsync($"""UPDATE crew."RestSignatures" SET "Role"='MASTER' WHERE "LedgerId"={ledger.Id}""", Ct));
        await using (var audit = Db())
            Assert.Contains(await audit.AuditEvents.Where(e => e.EntityType == "CrewRestSignature" && e.ResourceId == ledger.Id).ToArrayAsync(Ct), e => e.AfterRevision == signed.Revision);

        // Exception under A2.3.14: requested by the office, decided by another person, never by the requester or the seafarer.
        await As(office);
        var exception = new CrewRestExceptionCommand(Guid.NewGuid(), null, SeedVessel.Id, start.AddDays(1).AddHours(6), start.AddDays(1).AddHours(12), "SHIP_SAFETY", "FICTIONAL steering gear failure in narrow waters");
        var requested = await Accepted(client, path + "/exceptions", exception);
        Assert.Contains("validation_failed", await Refused(client, path + "/exceptions", exception with { Id = Guid.NewGuid(), Basis = "COLLECTIVE_AGREEMENT" }, HttpStatusCode.BadRequest));
        Assert.Contains("separation_of_duties", await Refused(client, $"{path}/exceptions/{exception.Id}/decision", new CrewRestExceptionDecisionCommand(requested.Version, CrewRestRecordPolicy.Approve, null), HttpStatusCode.Forbidden));
        await As(seafarer);
        Assert.Contains("separation_of_duties", await Refused(client, $"{path}/exceptions/{exception.Id}/decision", new CrewRestExceptionDecisionCommand(requested.Version, CrewRestRecordPolicy.Approve, null), HttpStatusCode.Forbidden));
        // The appointment has ended since: the old master signature stays (history), and the view says the appointment is no longer current.
        await As(master, ended);
        Assert.Contains((await Read<CrewRestMonthView>(client, $"{path}/months?assignmentId={SeedVessel.Id}&month={monthText}")).Signatures,
            s => s.Role == CrewRestRecordPolicy.Master && s.AuthorityId == masterAppointment.Id && s.AppointmentCurrent == false);
        var decided = await Accepted(client, $"{path}/exceptions/{exception.Id}/decision", new CrewRestExceptionDecisionCommand(requested.Version, CrewRestRecordPolicy.Approve, "FICTIONAL confirmed from the deck log"));
        Assert.Contains("invalid_transition", await Refused(client, $"{path}/exceptions/{exception.Id}/decision", new CrewRestExceptionDecisionCommand(decided.Version, CrewRestRecordPolicy.Reject, "FICTIONAL"), HttpStatusCode.Conflict));
        await using (var audit = Db())
        {
            var rows = await audit.AuditEvents.Where(e => e.EntityType == "CrewRestException" && e.ResourceId == exception.Id).ToArrayAsync(Ct);
            Assert.Contains(rows, e => e.BeforeRevision == null && e.AfterRevision == 1); Assert.Contains(rows, e => e.BeforeRevision == 1 && e.AfterRevision == 2);
        }
        // A decision is final and a request never starts decided, also below the application.
        await using (var raw = Db())
        {
            await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlAsync($"""UPDATE crew."RestExceptions" SET "State"='REQUESTED', "DecidedBy"=NULL, "DecidedAt"=NULL, "DecisionReason"=NULL WHERE "Id"={exception.Id}""", Ct));
            await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlAsync($"""UPDATE crew."RestExceptions" SET "DecisionReason"='FICTIONAL rewrite' WHERE "Id"={exception.Id}""", Ct));
        }

        // The breach list counts only verified records; without an approved rule nothing is a breach and nothing is compliant: the days are UNKNOWN.
        var list = await Read<CrewRestViolationView>(client, $"{path}/violations?month={monthText}");
        Assert.Empty(list.Rows); Assert.Equal("REVIEW", list.RuleState);
        Assert.Contains(list.Unknown, u => u.Member.AssignmentId == SeedVessel.Id && u.UnknownDays == CrewRestRecordPolicy.Days(month));
        Assert.Contains(list.Exceptions, e => e.Id == exception.Id && e.State == CrewRestRecordPolicy.Approved);
        using (var breaches = await client.GetAsync($"/api/v1/{path}/violations/export?month={monthText}", Ct)) Assert.Equal(HttpStatusCode.OK, breaches.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/{path}/violations?month=2999-01", Ct)).StatusCode);
    }
}
