using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// RAD-008-S1: the remote operation profile is the customer's declaration approved by a second person; events are closed types from a person
// or a connected system; only a matching event of the active rule opens an intervention and only its claimant closes it.
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-008")]
public sealed class RemoteOperationPolicyTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 30, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_valid_profile_draft_has_no_errors_and_stores_its_rule_in_a_fixed_form()
    {
        Assert.Empty(RemoteOperationPolicy.ValidateProfile("FICTIONAL-RC2", "FICTIONAL ROC", "ROC-1", "+00 000", ["ALARM_RAISED", "LINK_LOST"], ["FIRE", "BILGE"], 15));
        Assert.Equal("LINK_LOST,ALARM_RAISED", RemoteOperationPolicy.OpenOn(["ALARM_RAISED", "LINK_LOST"]));
        Assert.Equal("", RemoteOperationPolicy.OpenOn([]));
        Assert.Equal("BILGE,FIRE", RemoteOperationPolicy.AlarmClasses(["FIRE", "BILGE"]));
        Assert.Equal("", RemoteOperationPolicy.AlarmClasses(null));
        Assert.True(RemoteOperationPolicy.ValidOpenOn("LINK_LOST,ALARM_RAISED"));
        Assert.False(RemoteOperationPolicy.ValidOpenOn("ALARM_RAISED,LINK_LOST"));
        Assert.True(RemoteOperationPolicy.ValidAlarmClasses("BILGE,FIRE"));
        Assert.False(RemoteOperationPolicy.ValidAlarmClasses("FIRE,BILGE"));
    }

    [Theory]
    [InlineData(" ", "autonomyClass", "required")]
    [InlineData("A\u0001B", "autonomyClass", "invalid")]
    public void The_class_is_required_free_text(string autonomy, string field, string code) =>
        Assert.Equal([code], RemoteOperationPolicy.ValidateProfile(autonomy, null, null, null, [], null, 10)[field]);

    [Fact]
    public void Only_link_lost_and_alarm_raised_may_open_automatically_and_alarm_classes_need_the_alarm_rule()
    {
        Assert.Contains("openOn", RemoteOperationPolicy.ValidateProfile("X", null, null, null, ["LINK_RESTORED"], null, 10).Keys);
        Assert.Contains("openOn", RemoteOperationPolicy.ValidateProfile("X", null, null, null, ["LINK_LOST", "LINK_LOST"], null, 10).Keys);
        Assert.Equal(["requires_alarm_rule"], RemoteOperationPolicy.ValidateProfile("X", null, null, null, ["LINK_LOST"], ["FIRE"], 10)["alarmClasses"]);
        Assert.Contains("alarmClasses", RemoteOperationPolicy.ValidateProfile("X", null, null, null, ["ALARM_RAISED"], ["fire alarm"], 10).Keys);
        Assert.Contains("alarmClasses", RemoteOperationPolicy.ValidateProfile("X", null, null, null, ["ALARM_RAISED"], [.. Enumerable.Range(0, 21).Select(i => "C" + i)], 10).Keys);
        Assert.Contains("responseMinutes", RemoteOperationPolicy.ValidateProfile("X", null, null, null, [], null, 0).Keys);
        Assert.Contains("responseMinutes", RemoteOperationPolicy.ValidateProfile("X", null, null, null, [], null, 1441).Keys);
        Assert.Contains("rocContact", RemoteOperationPolicy.ValidateProfile("X", null, null, new string('a', 201), [], null, 10).Keys);
    }

    [Fact]
    public void A_draft_is_approved_only_by_another_person()
    {
        var author = Guid.NewGuid();
        Assert.Null(RemoteOperationPolicy.CanApprove("DRAFT", author, Guid.NewGuid()));
        Assert.Equal(RemoteOperationPolicy.SeparationOfDuties, RemoteOperationPolicy.CanApprove("DRAFT", author, author));
        foreach (var state in new[] { "ACTIVE", "SUPERSEDED", "DISCARDED", "RETIRED" })
            Assert.Equal(RemoteOperationPolicy.ProfileNotDraft, RemoteOperationPolicy.CanApprove(state, author, Guid.NewGuid()));
    }

    [Fact]
    public void Without_an_active_profile_the_feature_is_off_and_never_normal()
    {
        Assert.Equal("NOT_CONFIGURED", RemoteOperationPolicy.OverviewState(false, false));
        Assert.Equal("PENDING_APPROVAL", RemoteOperationPolicy.OverviewState(false, true));
        Assert.Equal("ACTIVE", RemoteOperationPolicy.OverviewState(true, true));
    }

    [Theory]
    [InlineData("OPERATOR_NOTE", null, "FICTIONAL note", true)]
    [InlineData("MODE_CHANGE", "REMOTE", null, true)]
    [InlineData("CONTROL_HANDOVER", "ONBOARD", null, true)]
    [InlineData("LINK_LOST", null, null, false)]
    [InlineData("ALARM_RAISED", "FIRE", null, false)]
    [InlineData("OPERATOR_NOTE", null, " ", false)]
    [InlineData("MODE_CHANGE", null, null, false)]
    [InlineData("MODE_CHANGE", "two words", null, false)]
    [InlineData("SOMETHING_ELSE", null, null, false)]
    public void A_person_records_a_note_or_declares_a_mode_or_control_change(string type, string? subject, string? note, bool valid) =>
        Assert.Equal(valid, RemoteOperationPolicy.ValidateEvent("PERSON", type, subject, note, null, null, null, At).Count == 0);

    [Fact]
    public void A_connected_system_names_its_source_external_id_and_source_time_and_never_sends_a_person_note()
    {
        Assert.Empty(RemoteOperationPolicy.ValidateEvent("INTEGRATION", "LINK_LOST", null, null, "ROC-A", "evt-1", At, At));
        Assert.Empty(RemoteOperationPolicy.ValidateEvent("INTEGRATION", "ALARM_CLEARED_BY_SOURCE", null, null, "ROC-A", "evt-2", At, At));
        Assert.Empty(RemoteOperationPolicy.ValidateEvent("INTEGRATION", "ALARM_RAISED", "FIRE", "FICTIONAL detail", "ROC-A", "evt-3", At, At));
        Assert.Equal(["not_allowed"], RemoteOperationPolicy.ValidateEvent("INTEGRATION", "OPERATOR_NOTE", null, "x", "ROC-A", "evt-4", At, At)["type"]);
        var missing = RemoteOperationPolicy.ValidateEvent("INTEGRATION", "LINK_LOST", null, null, null, null, null, At);
        Assert.Equal(["required"], missing["source"]); Assert.Equal(["required"], missing["externalId"]); Assert.Equal(["required"], missing["sourceTime"]);
        Assert.Equal(["invalid"], RemoteOperationPolicy.ValidateEvent("INTEGRATION", "LINK_LOST", null, null, "ROC-A", " padded", At, At)["externalId"]);
        Assert.Equal(["future"], RemoteOperationPolicy.ValidateEvent("INTEGRATION", "LINK_LOST", null, null, "ROC-A", "e", At.AddMinutes(6), At)["sourceTime"]);
        Assert.Empty(RemoteOperationPolicy.ValidateEvent("INTEGRATION", "LINK_LOST", null, null, "ROC-A", "e", At.AddMinutes(4), At));
        Assert.Equal(["invalid"], RemoteOperationPolicy.ValidateEvent("INTEGRATION", "LINK_LOST", "X", null, "ROC-A", "e", At, At)["subjectCode"]);
        Assert.Contains("note", RemoteOperationPolicy.ValidateEvent("INTEGRATION", "LINK_LOST", null, new string('n', 1001), "ROC-A", "e", At, At).Keys);
    }

    [Fact]
    public void A_source_time_with_any_offset_is_stored_as_the_same_instant_in_utc()
    {
        var local = new DateTimeOffset(2026, 12, 30, 11, 0, 0, TimeSpan.FromHours(3));
        var utc = RemoteOperationPolicy.Utc(local);
        Assert.Equal(TimeSpan.Zero, utc.Offset); Assert.Equal(At, utc);
        Assert.True(RemoteOperationPolicy.SameTime(local, At));
        Assert.True(RemoteOperationPolicy.SameTime(At, At.AddTicks(9)));
        Assert.False(RemoteOperationPolicy.SameTime(At, At.AddTicks(10)));
    }

    [Fact]
    public void An_approved_retirement_switches_the_feature_off_and_needs_a_second_person_too()
    {
        Assert.Equal("ACTIVE", RemoteOperationPolicy.Approved("CONFIGURATION"));
        Assert.Equal("RETIRED", RemoteOperationPolicy.Approved("RETIREMENT"));
        var author = Guid.NewGuid();
        Assert.Equal(RemoteOperationPolicy.SeparationOfDuties, RemoteOperationPolicy.CanApprove("DRAFT", author, author));
        Assert.Equal(RemoteOperationPolicy.ProfileNotDraft, RemoteOperationPolicy.CanApprove("RETIRED", author, Guid.NewGuid()));
        // After the retirement there is no ACTIVE revision: NOT_CONFIGURED, never normal.
        Assert.Equal("NOT_CONFIGURED", RemoteOperationPolicy.OverviewState(false, false));
        Assert.Contains("RETIRED", RemoteOperationPolicy.ProfileStates);
        Assert.Contains(RemoteOperationPolicy.IntegrationActorRequired, RemoteOperationPolicy.Codes);
    }

    [Fact]
    public void Only_a_chosen_opening_type_and_a_listed_alarm_class_open_an_intervention()
    {
        Assert.True(RemoteOperationPolicy.Opens("LINK_LOST", "", "LINK_LOST", null));
        Assert.False(RemoteOperationPolicy.Opens("", "", "LINK_LOST", null));
        Assert.False(RemoteOperationPolicy.Opens("LINK_LOST", "", "ALARM_RAISED", "FIRE"));
        Assert.True(RemoteOperationPolicy.Opens("ALARM_RAISED", "", "ALARM_RAISED", "ANY"));
        Assert.True(RemoteOperationPolicy.Opens("LINK_LOST,ALARM_RAISED", "BILGE,FIRE", "ALARM_RAISED", "FIRE"));
        Assert.False(RemoteOperationPolicy.Opens("LINK_LOST,ALARM_RAISED", "BILGE,FIRE", "ALARM_RAISED", "ENGINE"));
        // A restored link or a cleared alarm never opens and never closes anything; it is shown on the live intervention.
        foreach (var type in new[] { "LINK_RESTORED", "ALARM_CLEARED_BY_SOURCE", "MODE_CHANGE", "CONTROL_HANDOVER", "OPERATOR_NOTE" })
            Assert.False(RemoteOperationPolicy.Opens("LINK_LOST,ALARM_RAISED", "", type, "X"));
        Assert.Equal("LINK_LOST", RemoteOperationPolicy.Counterpart("LINK_RESTORED"));
        Assert.Equal("ALARM_RAISED", RemoteOperationPolicy.Counterpart("ALARM_CLEARED_BY_SOURCE"));
        Assert.Null(RemoteOperationPolicy.Counterpart("LINK_LOST"));
    }

    [Fact]
    public void An_intervention_is_claimed_once_and_closed_only_by_its_claimant()
    {
        var claimant = Guid.NewGuid();
        Assert.Null(RemoteOperationPolicy.CanClaim("OPEN"));
        foreach (var state in new[] { "CLAIMED", "RESOLVED", "HANDED_OVER" }) Assert.Equal(RemoteOperationPolicy.InterventionNotOpen, RemoteOperationPolicy.CanClaim(state));
        Assert.Null(RemoteOperationPolicy.CanClose("CLAIMED", claimant, claimant));
        Assert.Equal(RemoteOperationPolicy.ClaimantRequired, RemoteOperationPolicy.CanClose("CLAIMED", claimant, Guid.NewGuid()));
        foreach (var state in new[] { "OPEN", "RESOLVED", "HANDED_OVER" }) Assert.Equal(RemoteOperationPolicy.InterventionNotClaimed, RemoteOperationPolicy.CanClose(state, claimant, claimant));
    }

    [Fact]
    public void Due_time_follows_the_profile_and_overdue_is_derived_for_live_interventions_only()
    {
        var due = RemoteOperationPolicy.Due(At, 15);
        Assert.Equal(At.AddMinutes(15), due);
        Assert.False(RemoteOperationPolicy.Overdue("OPEN", due, due));
        Assert.True(RemoteOperationPolicy.Overdue("OPEN", due, due.AddSeconds(1)));
        Assert.True(RemoteOperationPolicy.Overdue("CLAIMED", due, due.AddMinutes(1)));
        Assert.False(RemoteOperationPolicy.Overdue("RESOLVED", due, due.AddDays(1)));
        Assert.False(RemoteOperationPolicy.Overdue("HANDED_OVER", due, due.AddDays(1)));
    }

    [Fact]
    public void Codes_and_texts_are_bounded()
    {
        Assert.True(RemoteOperationPolicy.Code("ROC-A.1:x_y"));
        Assert.False(RemoteOperationPolicy.Code("-ROC")); Assert.False(RemoteOperationPolicy.Code("")); Assert.False(RemoteOperationPolicy.Code(new string('A', 65)));
        Assert.False(RemoteOperationPolicy.Code("ROÇ"));
        Assert.Equal("a\nb", RemoteOperationPolicy.Text("  a\nb ", 10));
        Assert.Null(RemoteOperationPolicy.Text("a\u0007b", 10)); Assert.Null(RemoteOperationPolicy.Text("   ", 10)); Assert.Null(RemoteOperationPolicy.Text("abc", 2));
        // The closed refusal codes are distinct and never contain spaces.
        Assert.Equal(RemoteOperationPolicy.Codes.Length, RemoteOperationPolicy.Codes.Distinct().Count());
        Assert.All(RemoteOperationPolicy.Codes, c => Assert.DoesNotContain(' ', c));
    }
}
