using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api.Tests;

// STCW-01 test fixture: a person document submitted by a synthetic declarer, through the audited SaveChanges path. SubmittedPersonCredential is never
// verified; verification is a separate human decision with a scanned copy (PersonCredentialApiTests). VerifiedPersonCredential is test-only: it plays a
// recorded human decision of a named synthetic verifier account, so that the readers' checks (appointment of the verifier, QA8 persons) can be tested on
// each account combination. It is never used by a seed fixture and never stands for real verified evidence.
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
    private async Task<Guid> VerifiedPersonCredential(Guid holder, Guid declarer, Guid verifier, CrewAuthority? authority)
    {
        await using var db = Db(); var now = DateTimeOffset.UtcNow; var today = DateOnly.FromDateTime(now.UtcDateTime);
        var row = new PersonCredential { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), PersonId = holder, CreatedBy = declarer.ToString("D"), CreatedAt = now,
            SubmittedBy = declarer.ToString("D"), SubmittedAt = now, State = PersonCredentialStates.Verified };
        row.Capture(new("FICTIONAL-COC", "FICTIONAL-NO-1", null, "FICTIONAL issuer", null, today.AddYears(-1), PersonCredentialExpiryKinds.Dated, today.AddYears(1),
            null, null, null, null, null, null, null));
        var file = new PersonCredentialFile { TenantId = row.TenantId, Id = Guid.NewGuid(), CredentialId = row.Id, ActorId = declarer, Mime = "image/png", Length = 1, Checksum = new string('0', 64),
            State = "CleanTransport", CreatedAt = now, ScannedAt = now, ScannerReference = "FICTIONAL-scan", RetentionReference = "FICTIONAL-retention" };
        db.PersonCredentials.Add(row); db.PersonCredentialFiles.Add(file);
        db.PersonCredentialRevisions.Add(new() { TenantId = row.TenantId, CredentialId = row.Id, Revision = 1, Action = "Submit", State = PersonCredentialStates.Submitted, ActorId = declarer.ToString("D"), RecordedAt = now });
        db.PersonCredentialRevisions.Add(new() { TenantId = row.TenantId, CredentialId = row.Id, Revision = 2, Action = "Verify", State = PersonCredentialStates.Verified, ActorId = verifier.ToString("D"), RecordedAt = now });
        db.PersonCredentialVerifications.Add(new() { TenantId = row.TenantId, Id = Guid.NewGuid(), CredentialId = row.Id, CredentialRevision = 1, Sequence = 1, Decision = PersonCredentialDecisions.Verified,
            Rationale = "FICTIONAL compared with the scanned copy", EvidenceFileId = file.Id, ActorId = verifier.ToString("D"), RecordedAt = now,
            AuthorityId = authority?.Id, AuthorityRoleId = authority?.RoleId, AuthorityVesselId = authority?.VesselId });
        await db.SaveChangesAsync(Ct);
        return row.Id;
    }
}
