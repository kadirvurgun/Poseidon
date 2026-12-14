namespace Poseidon.Domain;

// SYSADMIN-02 (product owner request 13.12.2026: "admin kullanıcının hiçbir işi onaya gitmesin, uygulamayı o hesapla kurgulayacaksın").
// A customer-controlled tenant setting, IdentityPolicySettings.SystemAdministratorSelfApproval, OFF by default: the default stays the
// four-eyes rule of 54.02 Rev4 (paragraphs 43-66 and 167-169: maker and approver are different people) and 52.02 Rev3 ("Parola ve MFA":
// author != approver). Turning it on is itself an identity policy change, so it needs a second approver the first time.
//
// When ON, a HUMAN actor holding the built-in system administrator profile in a normal (not impersonated) session may approve/publish
// its OWN administrative configuration work. Exactly these commands, nothing else:
//   - TenantRolePublish            POST /api/v1/access/roles/{id}/publish       (publisher_is_author waived; self_elevation, publisher_not_human
//                                                                                   and exceeds_grantor_authority stay)
//   - IdentityPolicyApprove/Reject POST /api/v1/identity/policy/draft/approve|reject (separation_of_duties waived; human_actor_required stays)
//   - CompanyRuleDecide APPROVE    POST /api/v1/company-rules/{id}/decision     (separation_of_duties waived; rule_incomplete stays)
//   - TenantDefinitionDecide PUBLISH POST /api/v1/tenant-definitions/{id}/decision (separation_of_duties waived; definition_incomplete stays)
// Every self-approval is recorded with the security event result self_approved_by_system_administrator, next to the EF write audit that
// already shows the same person as author and approver.
//
// Deliberately NOT covered (they keep their separation of duties whatever the setting says): operational ship/tug safety decisions
// (departure, towage, tug readiness/closure, watch handover, arrival), permits to work, SIMOPS reviews, isolation/gas verification, risk
// assessments and risk templates/methods, MoC, emergency plans, safety events/investigations, incident learning, human sign-offs and
// attestations (human.*), work order/defect closure and verification, certificate/crew/competence verification, HR decisions,
// regulatory reviews and expert verdicts, applicability overrides, reconciliation sign-off and record purge, cyber/OT authorisation,
// integration activation, workflow publication and task decisions, configuration parameters (ParameterGovernance), membership
// delegations, rewards, UAT/pilot release gates.
public static class SystemAdministratorSelfApproval
{
    public const string Outcome = "self_approved_by_system_administrator";

    public const string TenantRolePublish = "TenantRolePublish", IdentityPolicyDecision = "IdentityPolicyDecision", CompanyRuleApprove = "CompanyRuleApprove",
        TenantDefinitionPublish = "TenantDefinitionPublish";

    /// <summary>The closed list of commands the setting may cover.</summary>
    public static readonly string[] CoveredCommands = [TenantRolePublish, IdentityPolicyDecision, CompanyRuleApprove, TenantDefinitionPublish];

    /// <summary>All four conditions are required: the tenant opted in, the actor holds the system administrator profile, is a person and
    /// is not acting behind an impersonation.</summary>
    public static bool Applies(bool tenantSetting, bool systemAdministrator, bool human, bool impersonated) =>
        tenantSetting && systemAdministrator && human && !impersonated;
}
