namespace Poseidon.Domain;

// NP-02 safety QA7, finding 7: the first person-account links of a tenant. A link is approved through the API only by an account with an active link of its own
// whose proposer is resolved to another person (ApprovalRefusal), so a tenant without any link can never start. A named platform operator (never a tenant account)
// approves the first links outside the tenant API (DbMigrator 'hr-link-bootstrap'), with an identity-check reason, while no link of the tenant was approved through the
// API, and at most Cap links ever: two HR accounts, each proposing the other's link, are enough for ApprovalRefusal to work from then on.
public static class HrLinkBootstrapPolicy
{
    public const int Cap = 2;
    public const int ReasonMinLength = 20;
    // The approver recorded on the link: the prefix can never be a tenant account id (a GUID) or an API author.
    public const string ApproverPrefix = "platform-operator:";

    public static bool ValidOperator(string? name) => name is { Length: >= 3 and <= 64 } && !Guid.TryParse(name, out _) &&
        name.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-' or '_') && name[0] is >= 'a' and <= 'z';
    public static string Approver(string name) => ApproverPrefix + name;
    public static bool ByOperator(string? approvedBy) => approvedBy?.StartsWith(ApproverPrefix, StringComparison.Ordinal) == true;
    public static bool ValidReason(string? reason) => reason?.Trim() is { Length: >= ReasonMinLength and <= HrSourcePolicy.ReasonMaxLength - 64 } r && !r.Any(char.IsControl);

    // null: the operator may approve this link. humanAccount: the linked account is a human account of the tenant. linkApprovals: the approvedBy of every link of the tenant ever approved (Active or Ended).
    public static string? Refusal(string? operatorName, string? reason, string state, IReadOnlyCollection<string> authors, Guid account, bool employmentActive, bool humanAccount, IReadOnlyCollection<(string State, string ApprovedBy)> linkApprovals)
    {
        if (!ValidOperator(operatorName)) return "invalid_operator";
        if (!ValidReason(reason)) return "identity_check_reason_required";
        if (state != "Proposed") return "invalid_transition";
        if (!employmentActive) return "hr_employment_not_active";
        // NP-02 safety QA8, finding 4: the API links only a human account of the tenant (HumanAccounts); the operator path asks the same of the database
        // (an administrator-provisioned account with an accepted invitation and one active membership).
        if (!humanAccount) return "human_account_required";
        // A tenant HR account proposed the link through the API; the linked account never proposed its own link.
        if (authors.Count == 0 || authors.Any(a => !Guid.TryParse(a, out var id) || id == Guid.Empty || id == account)) return "proposer_required";
        // Once a link of the tenant was approved through the API (an active one, or one that HR has since ended), the tenant decides itself: ApprovalRefusal only.
        if (linkApprovals.Any(l => !ByOperator(l.ApprovedBy))) return "bootstrap_closed";
        if (linkApprovals.Count(l => ByOperator(l.ApprovedBy)) >= Cap) return "bootstrap_cap_reached";
        return null;
    }
}
