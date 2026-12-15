namespace Poseidon.Domain;

// NP-02. The owning readers can only say "this needs a qualified person": they never read a positive state themselves. When exactly that qualified record
// exists - the shared crew evaluation of the same tug and window, or the Chief Engineer's verification of the same equipment - the open question is answered
// by it. Nothing else turns an UNKNOWN into a PASS, and a FAIL is never touched.
public static class TugReadinessEvidencePolicy
{
    public const string CrewConfirmed = "ConfirmedByCrewEvaluation", EquipmentConfirmed = "ConfirmedByChiefEngineerVerification";
    private static readonly string[] CrewQuestions = ["CrewAssignment:ManningFitnessRestCompetenceQualificationRequired", "CrewCertificate:CredentialQualificationRequired", "CrewCertificate:CertificateCoverageMissing"];
    private const string EquipmentQuestion = "Equipment:EquipmentConditionQualificationRequired";

    // The evaluation answers for the crew only as a whole: every criterion observed and passed (manning, certificates, towage competence, familiarization, work and rest).
    public static bool CrewProven(bool observed, IReadOnlyCollection<TugReadinessCheck> crew) => observed && crew.Count > 0 && crew.All(c => c.Result == TugReadinessEngine.Pass) &&
        TugCrewCompetencePolicy.Criteria.All(k => crew.Any(c => c.Reason.StartsWith(k + ":", StringComparison.Ordinal)));
    public static TugReadinessCheck Crew(TugReadinessCheck fact, bool proven) =>
        proven && fact.Result == TugReadinessEngine.Unknown && CrewQuestions.Contains(fact.Reason) ? fact with { Result = TugReadinessEngine.Pass, Reason = fact.Reason.Split(':')[0] + ":" + CrewConfirmed } : fact;

    // Item = a record of the equipment screen linked to this equipment. Only a record about the equipment itself (OtherEquipment) answers for it: a fender or a towline that somebody linked
    // to the main engine says nothing about the main engine. Every linked record has to pass, and the verification must be younger than the last change of the equipment record.
    public static TugReadinessCheck Equipment(TugReadinessCheck fact, IReadOnlyCollection<(string Kind, string Result, DateTimeOffset? VerifiedAt)> items, DateTimeOffset? changedAt) =>
        fact.Result == TugReadinessEngine.Unknown && fact.Reason == EquipmentQuestion && items.Any(i => i.Kind == TowEquipmentPolicy.OtherEquipment) && changedAt != null &&
        items.All(i => i.Result == TugReadinessEngine.Pass && i.VerifiedAt >= changedAt) ? fact with { Result = TugReadinessEngine.Pass, Reason = "Equipment:" + EquipmentConfirmed } : fact;
}
