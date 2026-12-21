using System.Data;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

// NP-02 safety QA7, finding 7: the first person-account links of a tenant (HrLinkBootstrapPolicy). A tenant HR account proposes the link through the API as always;
// a named platform operator, who is never a tenant account, approves it here on the server with the database secret and an identity-check reason (read from
// POSEIDON_BOOTSTRAP_REASON or standard input, never a process argument, never printed). The write is one SERIALIZABLE, audited SaveChanges attributed to
// platform-operator:<name>; the link records that approver and an HR state change keeps the reason. Refused once any link of the tenant was approved through the API
// and after HrLinkBootstrapPolicy.Cap operator approvals; from then on every link goes through the API approval (ApprovalRefusal).
internal static class HrLinkBootstrapCommand
{
    public const string Flag = "hr-link-bootstrap";
    public const string Usage = "Usage: hr-link-bootstrap <tenant-code> <proposed-link-id> <operator-name>   (identity-check reason in POSEIDON_BOOTSTRAP_REASON or on standard input)";
    internal const string ReasonPrefix = "OPERATOR_BOOTSTRAP_IDENTITY_CHECK: ";

    public static async Task<int> RunAsync(string connection, string[] args, Func<string?> environment, TextReader input, TextWriter output, CancellationToken ct = default)
    {
        if (args.Length != 4 || !Guid.TryParse(args[2], out var link) || link == Guid.Empty) return IdentityCommand.Fail(Usage);
        var name = args[3];
        if (!HrLinkBootstrapPolicy.ValidOperator(name)) return IdentityCommand.Fail("Operator name: 3-64 characters a-z, 0-9, '.', '-', '_', starting with a letter.");
        if (await IdentityCommand.TenantByCode(connection, args[1]) is not { } tenant) return IdentityCommand.Fail("Unknown tenant code.");
        var reason = IdentityCommand.ReadPassword(environment, input)?.Trim();
        var approver = HrLinkBootstrapPolicy.Approver(name);
        await using var db = new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, tenant.Id,
            new ActorContext(approver, "System", Guid.NewGuid().ToString(), Source: "OperatorCli"));
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var row = await db.HrPersonAccounts.SingleOrDefaultAsync(x => x.Id == link, ct);
            if (row == null) return IdentityCommand.Fail("Unknown proposed link in this tenant.");
            var employmentActive = await db.Employments.AnyAsync(e => e.Id == row.EmploymentId && e.PersonId == row.PersonId && e.State == "Active", ct);
            var human = await HumanAccount(db, row.AccountId, ct);
            var approvals = (await db.HrPersonAccounts.AsNoTracking().Where(x => x.ApprovedBy != null).Select(x => new { x.State, x.ApprovedBy }).ToArrayAsync(ct)).Select(x => (x.State, x.ApprovedBy!)).ToArray();
            if (HrLinkBootstrapPolicy.Refusal(name, reason, row.State, row.Authors, row.AccountId, employmentActive, human, approvals) is { } refusal) return IdentityCommand.Fail("Refused: " + refusal);
            var now = db.Clock.GetUtcNow();
            db.HrStateChanges.Add(new() { TenantId = tenant.Id, Id = Guid.NewGuid(), LegalEntityId = row.LegalEntityId, SubjectKind = "AccountLink", SubjectId = row.Id, FromState = row.State, ToState = "Active",
                Reason = ReasonPrefix + reason, ActorId = approver, RecordedAt = now });
            (row.ApprovedBy, row.ApprovedAt, row.State, row.Revision) = (approver, now, "Active", checked(row.Revision + 1));
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (Exception error) when (PostgresFailure.IsDatabase(error))
        {
            // Another operator or an API approval ran at the same time: nothing was written; check the state and run again.
            return IdentityCommand.Fail($"Not applied ({error.GetType().Name}); nothing was written. Check the tenant's links and run again.");
        }
        output.WriteLine($"Person-account link {link:D} approved by {approver}.");
        return 0;
    }

    // NP-02 safety QA8, finding 4: the API approves a link only for a human account of the tenant (HrEndpoints HumanAccounts -> FederationSettings.People).
    // The operator command has no operator configuration, so it accepts the database form of a person only (TenantPeopleSource): an administrator-provisioned
    // account of type Human with a bound subject, whose single membership is active and came with an accepted invitation. An account that only the operator
    // configuration lists is refused here; adopt it first (identity adopt-configured). Whether the identity holder is the employee stays the operator's check.
    internal const string Provisioned = "AdminProvisioned";
    internal static async Task<bool> HumanAccount(PoseidonDbContext db, Guid account, CancellationToken ct) =>
        await db.UserAccounts.AsNoTracking().AnyAsync(u => u.Id == account && u.Source == Provisioned && u.AccountType == "Human" && u.Subject != null, ct) &&
        await db.AccountMemberships.AsNoTracking().CountAsync(m => m.AccountId == account, ct) == 1 &&
        await db.AccountMemberships.AsNoTracking().AnyAsync(m => m.AccountId == account && m.Source == Provisioned && m.Status == "Active" &&
            db.MembershipInvitations.Any(i => i.MembershipId == m.Id && i.Status == "Accepted"), ct);
}
