namespace Poseidon.Domain;

// UAT5 T26 (PO E2E 07.12.2026): an approver approved the approver list that authorised the approver.
// 52.02 paragraph:152 "Kullanıcı kendi yetkisini genişletemez; başka yetkili onayı ve sürüm kontrolü gerekir."
// 60.03 paragraph:546: nobody grants themselves an authority from the screen that defines it; 64.01 paragraph:981: no self approval through
// another role. A definition that names people as approvers, escalation contacts, owners or step holders gives each of them authority, so
// a person named in the text under decision never approves that text. Returning or rejecting gives nobody authority and stays open to
// them (the author/submitter rule of IntegrationPolicy.Decide still applies first). Conservative reading: being named at all counts, also
// when an earlier approved version already named the same person, because approving would renew the person's own authority.
public static class SelfAuthorizationPolicy
{
    public const string Code = "self_authorization";

    public static bool Blocks(string decision, Guid actor, IEnumerable<Guid> named) =>
        decision == "APPROVE" && named.Contains(actor);
}
