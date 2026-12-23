using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api.Tests;

// STCW-01 test fixture: a person document submitted by a synthetic declarer, through the audited SaveChanges path. It is never verified here;
// verification is a separate human decision with a scanned copy (PersonCredentialApiTests).
public sealed partial class DirectoryWorkspaceTests
{
    private async Task<Guid> SubmittedPersonCredential(Guid assignment, string type, string? number, DateOnly issue, DateOnly expiry)
    {
        await using var db = Db();
        var person = await db.CrewAssignments.Where(a => a.Id == assignment).Select(a => a.PersonId).SingleAsync(Ct);
        var now = DateTimeOffset.UtcNow;
        var row = new PersonCredential { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), PersonId = person, CreatedBy = "synthetic-inspector", CreatedAt = now,
            SubmittedBy = "synthetic-inspector", SubmittedAt = now, State = PersonCredentialStates.Submitted };
        row.Capture(new(type, number, number == null ? "FICTIONAL no number" : null, "FICTIONAL issuer", null, issue, PersonCredentialExpiryKinds.Dated, expiry,
            null, null, null, null, null, null, null));
        db.PersonCredentials.Add(row);
        db.PersonCredentialRevisions.Add(new() { TenantId = row.TenantId, CredentialId = row.Id, Revision = 1, Action = "Submit", State = row.State,
            ActorId = "synthetic-inspector", RecordedAt = now });
        await db.SaveChangesAsync(Ct);
        return row.Id;
    }
}
