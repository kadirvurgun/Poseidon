using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// PS-VDR-AN-01 domain rules (G01-G23); test ids T01-T24 refer to the analysis §17-19.
public sealed class VdrPolicyTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();

    [Fact] // G03 table and T02: without a company rule the master assesses first; with one the task waits for confirmation.
    public void Preservation_task_moves_only_along_the_g03_table()
    {
        Assert.Equal((VdrPolicy.Awaiting, (string?)null), VdrPolicy.Transition(VdrPolicy.Assessment, VdrPolicy.ConfirmNeed, A, null, false));
        Assert.Equal((VdrPolicy.Reported, (string?)null), VdrPolicy.Transition(VdrPolicy.Awaiting, VdrPolicy.Report, A, null, true));
        Assert.Equal("evidence_required", VdrPolicy.Transition(VdrPolicy.Awaiting, VdrPolicy.Report, A, null, false).Refusal);
        Assert.Equal((VdrPolicy.Verified, (string?)null), VdrPolicy.Transition(VdrPolicy.Reported, VdrPolicy.Verify, B, A, true));
        Assert.Equal((VdrPolicy.Awaiting, (string?)null), VdrPolicy.Transition(VdrPolicy.Reported, VdrPolicy.Return, B, A, true));
        Assert.Equal("invalid_state", VdrPolicy.Transition(VdrPolicy.Verified, VdrPolicy.Report, A, null, true).Refusal);
        Assert.Equal("invalid_state", VdrPolicy.Transition(VdrPolicy.Awaiting, VdrPolicy.Verify, B, null, true).Refusal);
        Assert.Equal("invalid_state", VdrPolicy.Transition(VdrPolicy.Reported, VdrPolicy.DeclareNotApplicable, A, A, true).Refusal);
        Assert.Equal("invalid_request", VdrPolicy.Transition(VdrPolicy.Awaiting, "CLOSE", A, null, true).Refusal);
    }

    [Fact] // T11: the person who reported cannot verify or return his own report, whatever second role he holds.
    public void Reporter_never_verifies_or_returns_his_own_report()
    {
        Assert.Equal("separation_of_duties", VdrPolicy.Transition(VdrPolicy.Reported, VdrPolicy.Verify, A, A, true).Refusal);
        Assert.Equal("separation_of_duties", VdrPolicy.Transition(VdrPolicy.Reported, VdrPolicy.Return, A, A, true).Refusal);
    }

    [Fact] // T12 / G04: an exception review keeps NOT_PRESERVED; the gap never becomes success.
    public void Not_preserved_stays_not_preserved_after_the_dpa_review()
    {
        Assert.Equal((VdrPolicy.NotPreserved, (string?)null), VdrPolicy.Transition(VdrPolicy.Reported, VdrPolicy.DeclareNotPreserved, A, A, false));
        Assert.Equal((VdrPolicy.NotPreserved, (string?)null), VdrPolicy.Transition(VdrPolicy.NotPreserved, VdrPolicy.ExceptionReview, B, null, false));
        Assert.Equal("invalid_state", VdrPolicy.Transition(VdrPolicy.NotPreserved, VdrPolicy.Report, A, null, true).Refusal);
        Assert.False(VdrPolicy.IsOpen(VdrPolicy.NotPreserved));
    }

    [Fact] // G05 step 3, T06: a digest difference or a failed scan quarantines; no source digest is a first receipt, never "verified history".
    public void Package_receipt_quarantines_on_digest_difference()
    {
        var a = new string('a', 64); var b = new string('b', 64);
        Assert.Equal((VdrPolicy.Quarantined, VdrPolicy.Mismatch, "HASH_MISMATCH"), VdrPolicy.Receive(a, b, "CLEAN", VdrPolicy.SyntheticCsv));
        Assert.Equal((VdrPolicy.ReadyForReview, VdrPolicy.SourceMatched, (string?)null), VdrPolicy.Receive(a, a.ToUpperInvariant(), "CLEAN", VdrPolicy.SyntheticCsv));
        Assert.Equal((VdrPolicy.ReadyForReview, VdrPolicy.FirstReceipt, (string?)null), VdrPolicy.Receive(a, null, "CLEAN", VdrPolicy.SyntheticCsv));
        Assert.Equal(VdrPolicy.Quarantined, VdrPolicy.Receive(a, null, "INFECTED", VdrPolicy.SyntheticCsv).State);
        Assert.Equal(VdrPolicy.Verifying, VdrPolicy.Receive(a, null, "NOT_SCANNED", VdrPolicy.SyntheticCsv).State);
        // G05 step 4: an unsupported format is kept as an evidence reference only.
        Assert.Equal((VdrPolicy.ReferenceOnly, VdrPolicy.FirstReceipt, "PROFILE_MISMATCH"), VdrPolicy.Receive(a, null, "CLEAN", "FURUNO_VR7000_RAW"));
    }

    [Fact] // G05/G09, T17: unknown content does not go ashore; audio and reference channels are never converted; consent is required.
    public void Derived_copy_needs_classification_consent_and_non_audio_channels()
    {
        Assert.Equal("content_class_unknown", VdrPolicy.CopyRefusal(VdrPolicy.ReadyForReview, VdrPolicy.UnknownContent, "consent-1", ["SOG"]));
        Assert.Equal("share_consent_required", VdrPolicy.CopyRefusal(VdrPolicy.ReadyForReview, VdrPolicy.NoAudio, " ", ["SOG"]));
        Assert.Equal("channel_not_convertible", VdrPolicy.CopyRefusal(VdrPolicy.ReadyForReview, VdrPolicy.Audio, "consent-1", ["SOG", "BRIDGE_AUDIO"]));
        Assert.Equal("channel_not_convertible", VdrPolicy.CopyRefusal(VdrPolicy.ReadyForReview, VdrPolicy.NoAudio, "consent-1", ["RADAR_IMAGE"]));
        Assert.Equal("package_quarantined", VdrPolicy.CopyRefusal(VdrPolicy.Quarantined, VdrPolicy.NoAudio, "consent-1", ["SOG"]));
        Assert.Null(VdrPolicy.CopyRefusal(VdrPolicy.ReadyForReview, VdrPolicy.Audio, "consent-1", ["SOG", "HEADING"]));
    }

    [Fact] // G10, T13: +03:00 becomes UTC; a time without a zone has no UTC instant and is never assumed.
    public void Source_time_keeps_its_offset_and_never_assumes_a_zone()
    {
        Assert.True(VdrPolicy.ParseSourceTime("2026-12-15T13:14:18+03:00", out var utc, out var offset));
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 10, 14, 18, TimeSpan.Zero), utc); Assert.Equal(180, offset);
        Assert.True(VdrPolicy.ParseSourceTime("2026-12-15T10:14:18Z", out var z, out _)); Assert.Equal(utc, z);
        Assert.True(VdrPolicy.ParseSourceTime("2026-12-15T13:14:18", out var none, out var noOffset)); Assert.Null(none); Assert.Null(noOffset);
        Assert.False(VdrPolicy.ParseSourceTime("15.12.2026 13:14", out _, out _));
        Assert.False(VdrPolicy.ParseSourceTime("2026-12-15T13:14:18+15:00", out _, out _));
        Assert.Equal(utc!.Value.AddSeconds(-8), VdrPolicy.Corrected(utc, -8));
        Assert.False(VdrPolicy.ExactOrdering([VdrPolicy.Exact, VdrPolicy.Approximate]));
        Assert.True(VdrPolicy.ExactOrdering([VdrPolicy.Exact, VdrPolicy.Exact]));
    }

    [Fact] // G09, T15: zero stays zero, missing stays empty, out-of-range is invalid.
    public void Sample_quality_separates_zero_missing_and_invalid()
    {
        Assert.Equal(VdrPolicy.Measured, VdrPolicy.SampleQuality("SOG", 0m, null, VdrPolicy.Measured));
        Assert.Equal(VdrPolicy.Missing, VdrPolicy.SampleQuality("RUDDER_FEEDBACK", null, null, VdrPolicy.Measured));
        Assert.Equal(VdrPolicy.Missing, VdrPolicy.SampleQuality("RUDDER_FEEDBACK", null, null, VdrPolicy.Missing));
        Assert.Equal(VdrPolicy.Invalid, VdrPolicy.SampleQuality("POSITION_LAT", 91m, null, VdrPolicy.Measured));
        Assert.Equal(VdrPolicy.Invalid, VdrPolicy.SampleQuality("POSITION_LON", -181m, null, VdrPolicy.Measured));
        Assert.Equal(VdrPolicy.Invalid, VdrPolicy.SampleQuality("HEADING", 360m, null, VdrPolicy.Measured));
        Assert.Equal(VdrPolicy.Invalid, VdrPolicy.SampleQuality("SOG", 3m, null, VdrPolicy.Missing));
        Assert.False(VdrPolicy.Convertible("VHF_AUDIO")); Assert.False(VdrPolicy.Convertible("NOT_A_CHANNEL")); Assert.True(VdrPolicy.Convertible("STW"));
    }

    [Fact] // T04: a job summary value has no second; a tug record needs its job.
    public void Job_summary_never_gets_a_time_and_tug_entries_need_their_job()
    {
        var job = Guid.NewGuid();
        Assert.Equal("summary_has_no_time", VdrPolicy.EntryRefusal(VdrPolicy.JobSummary, "2026-12-15T10:15:00Z", VdrPolicy.Exact, job));
        Assert.Null(VdrPolicy.EntryRefusal(VdrPolicy.JobSummary, null, VdrPolicy.TimeUnknown, job));
        Assert.Equal("tug_job_required", VdrPolicy.EntryRefusal(VdrPolicy.TugLog, "2026-12-15T10:12:00Z", VdrPolicy.Exact, null));
        Assert.Null(VdrPolicy.EntryRefusal(VdrPolicy.MasterStatement, "2026-12-15T10:14:26Z", VdrPolicy.Approximate, null));
        Assert.Equal("invalid_request", VdrPolicy.EntryRefusal(VdrPolicy.MasterStatement, null, VdrPolicy.Exact, null));
        // EXACT needs a zone: a time without one is never on the UTC line.
        Assert.Equal("occurred_at_invalid", VdrPolicy.EntryRefusal(VdrPolicy.MasterStatement, "2026-12-15T13:14:18", VdrPolicy.Exact, null));
        Assert.Null(VdrPolicy.EntryRefusal(VdrPolicy.MasterStatement, "2026-12-15T13:14:18", VdrPolicy.Approximate, null));
    }

    [Fact] // G11: the researcher never approves his own output; a decision needs a reason.
    public void Review_decision_keeps_separation_of_duties()
    {
        Assert.Null(VdrPolicy.ReviewDecisionRefusal(VdrPolicy.ReviewDraft, "SUBMIT", A, A, null));
        Assert.Equal("separation_of_duties", VdrPolicy.ReviewDecisionRefusal(VdrPolicy.ReviewDraft, "SUBMIT", B, A, null));
        Assert.Equal("separation_of_duties", VdrPolicy.ReviewDecisionRefusal(VdrPolicy.ReviewSubmitted, "VERIFY", A, A, "FICTIONAL reason ok"));
        Assert.Null(VdrPolicy.ReviewDecisionRefusal(VdrPolicy.ReviewSubmitted, "RETURN", B, A, "FICTIONAL reason ok"));
        Assert.Equal("invalid_request", VdrPolicy.ReviewDecisionRefusal(VdrPolicy.ReviewSubmitted, "VERIFY", B, A, "short"));
        Assert.Equal("invalid_state", VdrPolicy.ReviewDecisionRefusal(VdrPolicy.ReviewVerified, "RETURN", B, A, "FICTIONAL reason ok"));
    }

    [Fact] // T23: empty -> no data; 2 verified + 1 not preserved -> 66.7 %.
    public void Verified_ratio_counts_not_preserved_in_the_denominator()
    {
        Assert.Null(VdrPolicy.VerifiedRatio(0, 0));
        Assert.Equal(66.7m, VdrPolicy.VerifiedRatio(2, 3));
    }

    [Fact] // G01, T09, T01: no device or unknown needs a reason and a source date; "no device" never makes an exemption; the certificate is never VALID.
    public void Device_and_applicability_rules()
    {
        Assert.Equal(["status_reason", "status_source_date"], VdrPolicy.DeviceMissing(VdrPolicy.NoDevice, null, null, null, null, null, null, null, null));
        Assert.Contains("file_profile", VdrPolicy.DeviceMissing(VdrPolicy.Vdr, null, null, "M", "X", "S", new DateOnly(2020, 1, 1), null, null));
        Assert.Empty(VdrPolicy.DeviceMissing(VdrPolicy.SVdr, null, null, "M", "X", "S", new DateOnly(2020, 1, 1), "CSV", "1"));
        Assert.Equal("exemption_document_required", VdrPolicy.ApplicabilityRefusal(VdrPolicy.Exempted, "FICTIONAL reasoned basis", null));
        Assert.Equal("basis_required", VdrPolicy.ApplicabilityRefusal(VdrPolicy.OutOfScope, null, null));
        Assert.Null(VdrPolicy.ApplicabilityRefusal(VdrPolicy.ReviewRequired, null, null));
        var today = new DateOnly(2026, 12, 21);
        Assert.Equal("test_date_in_future", VdrPolicy.TestRefusal(today.AddDays(1), today, VdrPolicy.TestPassed, null, null, null, null));
        Assert.Equal("certificate_fields_together", VdrPolicy.TestRefusal(today, today, VdrPolicy.TestPassed, "Org", "C-1", null, null));
        Assert.Null(VdrPolicy.TestRefusal(today, today, VdrPolicy.TestPassed, "Org", null, null, null));
        Assert.Equal(VdrPolicy.CertificateMissing, VdrPolicy.CertificateState(null, null));
        Assert.Equal(VdrPolicy.CertificateDeclared, VdrPolicy.CertificateState("C-1", "EV-1"));
        // Phases 2-3 are company settings; the default (no approved setting) has both off.
        Assert.False(VdrPolicy.SettingDefault.AutomaticIntake); Assert.False(VdrPolicy.SettingDefault.AiSummary);
    }

    // ---- phases 2-3 (G22, opened by the product owner 23.12.2026) --------------------------------------------------------------
    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G22")]
    public void Setting_needs_a_share_consent_for_intake_and_observation_text_only_with_the_summary()
    {
        Assert.Empty(VdrPolicy.SettingErrors(VdrPolicy.SettingDefault));
        Assert.Equal(["share_consent_required"], VdrPolicy.SettingErrors(new(true, false, false, null))["intakeConsentRef"]);
        Assert.Empty(VdrPolicy.SettingErrors(new(true, true, true, "FICTIONAL-CONSENT-1")));
        Assert.Equal(["invalid_request"], VdrPolicy.SettingErrors(new(false, true, false, "FICTIONAL-CONSENT-1"))["intakeConsentRef"]);
        Assert.Equal(["invalid_request"], VdrPolicy.SettingErrors(new(false, false, true, null))["aiObservationText"]);
        Assert.Equal(["invalid_reference"], VdrPolicy.SettingErrors(new(true, false, false, " padded "))["intakeConsentRef"]);
        var id = Guid.NewGuid();
        Assert.NotEqual(VdrPolicy.SettingHash(id, 1, new(true, false, false, "A")), VdrPolicy.SettingHash(id, 1, new(true, true, false, "A")));
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G22")]
    public void Intake_csv_is_strict_and_never_keeps_audio_or_reference_rows()
    {
        static byte[] B(string s) => System.Text.Encoding.UTF8.GetBytes(s);
        var ok = VdrPolicy.ParseIntake(B(VdrPolicy.IntakeHeader + "\nSOG,1,2026-12-15T10:14:18Z,0,,kn,MEASURED\r\nBRIDGE_AUDIO,2,2026-12-15T10:14:18Z,,FICTIONAL words,,MEASURED\nRADAR_IMAGE,3,2026-12-15T10:14:18Z,,,,MEASURED\nHEADING,4,2026-12-15T13:14:18,,,deg,MISSING\n"));
        Assert.NotNull(ok);
        Assert.Equal(["SOG", "HEADING"], ok.Value.Rows.Select(r => r.Channel));
        Assert.Equal(0m, ok.Value.Rows[0].Value); Assert.Null(ok.Value.Rows[1].Value);
        Assert.Equal((2, true), (ok.Value.Excluded, ok.Value.HadAudio));
        Assert.DoesNotContain(ok.Value.Rows, r => r.Text != null && r.Text.Contains("FICTIONAL"));
        Assert.Null(VdrPolicy.ParseIntake(B("channel,seq\nSOG,1")));                                                  // wrong header
        Assert.Null(VdrPolicy.ParseIntake(B(VdrPolicy.IntakeHeader + "\nSOG,1,2026-12-15T10:14:18Z,abc,,kn,MEASURED"))); // not a number
        Assert.Null(VdrPolicy.ParseIntake(B(VdrPolicy.IntakeHeader + "\nSOG,1,2026-12-15T10:14:18Z,1,,kn,GOOD")));      // closed quality
        Assert.Null(VdrPolicy.ParseIntake(B(VdrPolicy.IntakeHeader + "\nSOG,1,t,1,,kn,MEASURED\nSOG,1,t,2,,kn,MEASURED"))); // duplicate key
        Assert.Null(VdrPolicy.ParseIntake([0xFF, 0xFE, 0x00]));                                                     // not UTF-8
        Assert.Equal(64, VdrPolicy.Sha256Of(B("x")).Length);
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G22")]
    public void Intake_is_decided_once_by_someone_other_than_the_uploader()
    {
        Guid uploader = Guid.NewGuid(), reviewer = Guid.NewGuid();
        Assert.Equal("separation_of_duties", VdrPolicy.IntakeDecisionRefusal(VdrPolicy.IntakeUnreviewed, VdrPolicy.IntakeAccept, uploader, uploader, null));
        Assert.Null(VdrPolicy.IntakeDecisionRefusal(VdrPolicy.IntakeUnreviewed, VdrPolicy.IntakeAccept, reviewer, uploader, null));
        Assert.Equal("invalid_request", VdrPolicy.IntakeDecisionRefusal(VdrPolicy.IntakeUnreviewed, VdrPolicy.IntakeReject, reviewer, uploader, null));
        Assert.Null(VdrPolicy.IntakeDecisionRefusal(VdrPolicy.IntakeUnreviewed, VdrPolicy.IntakeReject, reviewer, uploader, "FICTIONAL wrong vessel export"));
        Assert.Equal("invalid_state", VdrPolicy.IntakeDecisionRefusal(VdrPolicy.IntakeQuarantined, VdrPolicy.IntakeAccept, reviewer, uploader, null));
        Assert.Equal("invalid_state", VdrPolicy.IntakeDecisionRefusal(VdrPolicy.IntakeReviewed, VdrPolicy.IntakeReject, reviewer, uploader, "FICTIONAL second decision"));
        Assert.Equal("invalid_request", VdrPolicy.IntakeDecisionRefusal(VdrPolicy.IntakeUnreviewed, "VERIFY", reviewer, uploader, null));
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G22")]
    public void Ai_text_is_minimised_before_it_leaves_and_statements_are_personal()
    {
        var text = VdrPolicy.Redact("Called Ahmet Yilmaz on +90 532 000 00 00, mail fictional@example.test, line parted");
        Assert.DoesNotContain("Ahmet", text); Assert.DoesNotContain("532", text); Assert.DoesNotContain("example.test", text);
        Assert.Contains("line parted", text);
        // QA VDR-PHASE23: upper-case names and a rank followed by a name are removed too.
        var logged = VdrPolicy.Redact("AHMET YILMAZ on deck, C/O Veli called, Bosun ali ready, kaptan Mehmet ordered, towline parted");
        Assert.DoesNotContain("AHMET", logged); Assert.DoesNotContain("Veli", logged); Assert.DoesNotContain("ali", logged); Assert.DoesNotContain("Mehmet", logged);
        Assert.Contains("towline parted", logged);
        Assert.DoesNotContain("Yilmaz", VdrPolicy.Redact("C/O Ahmet Yilmaz on the bridge"));
        Assert.Equal("STEERING GEAR FAILURE", VdrPolicy.Redact("STEERING GEAR FAILURE", upperRuns: false));
        Assert.True(VdrPolicy.PersonalStatement(VdrPolicy.MasterStatement)); Assert.True(VdrPolicy.PersonalStatement(VdrPolicy.WitnessStatement));
        Assert.False(VdrPolicy.PersonalStatement(VdrPolicy.TugLog));
        Assert.Equal("AI_DRAFT_NOT_A_SAFETY_ASSESSMENT", VdrPolicy.AiLabel);
    }
}
