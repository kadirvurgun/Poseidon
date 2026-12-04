using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// OPEN-AUTOMATION; 54.03 Rev4 §7-9. Invented people, hours and holidays only.
[Trait("Requirement", "OPEN-AUTOMATION")]
public sealed class WorkflowRuntimeTests
{
    private static readonly WorkflowSubject Risk = WorkflowCatalog.Find("RISK_ASSESSMENT")!;
    private static readonly WorkflowSpan[] Office = [new("09:00", "12:00"), new("13:00", "18:00")];
    private static WorkflowCalendarContent Week(string zone = "Europe/Istanbul", WorkflowHoliday[]? holidays = null, WorkflowSpan[]? spans = null, int days = 5) =>
        new("FICTIONAL week", zone, [.. Enumerable.Range(1, days).Select(d => new WorkflowWorkday(d, spans ?? Office))], holidays ?? [], null);
    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute = 0) => new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    [Fact]
    public void Working_minutes_skip_the_night_the_break_the_weekend_and_a_holiday()
    {
        var friday = Utc(2026, 12, 4, 13); // 16:00 in Istanbul.
        Assert.Equal(Utc(2026, 12, 4, 15), WorkflowSettingPolicy.Due(Week(), friday, 120));
        Assert.Equal(Utc(2026, 12, 7, 7), WorkflowSettingPolicy.Due(Week(), friday, 180)); // Monday 10:00.
        Assert.Equal(Utc(2026, 12, 7, 11), WorkflowSettingPolicy.Due(Week(), friday, 360)); // 60 minutes after the break.
        var closed = Week(holidays: [new(new(2026, 12, 7), "FICTIONAL holiday", [])]); Assert.Equal(Utc(2026, 12, 8, 7), WorkflowSettingPolicy.Due(closed, friday, 180));
        var half = Week(holidays: [new(new(2026, 12, 5), "FICTIONAL extra Saturday", [new("10:00", "11:00")])]); Assert.Equal(Utc(2026, 12, 5, 8), WorkflowSettingPolicy.Due(half, friday, 180));
        // A start outside the working hours counts from the next opening.
        Assert.Equal(Utc(2026, 12, 7, 7), WorkflowSettingPolicy.Due(Week(), Utc(2026, 12, 5, 20), 60));
    }

    [Fact]
    public void A_clock_change_gives_no_free_hour_and_no_lost_hour()
    {
        var day = Week("Europe/Berlin", spans: [new("00:00", "24:00")], days: 7);
        // 28.03.2027 has 23 hours and 31.10.2027 has 25 hours in Berlin; the working minutes are real minutes.
        Assert.Equal(Utc(2027, 3, 27, 23).AddMinutes(1440), WorkflowSettingPolicy.Due(day, Utc(2027, 3, 27, 23), 1440)); Assert.Equal(Utc(2027, 10, 30, 22).AddMinutes(1440), WorkflowSettingPolicy.Due(day, Utc(2027, 10, 30, 22), 1440));
        // Night shift 02:00-04:00 on the day whose 02:00-03:00 does not exist: one hour is left, the rest is on the next day.
        var night = Week("Europe/Berlin", spans: [new("02:00", "04:00")], days: 7); Assert.Equal(Utc(2027, 3, 28, 2), WorkflowSettingPolicy.Due(night, Utc(2027, 3, 27, 23), 60)); Assert.Equal(Utc(2027, 3, 29, 1), WorkflowSettingPolicy.Due(night, Utc(2027, 3, 27, 23), 120));
    }

    [Fact]
    public void A_calendar_without_working_time_gives_no_date()
    {
        Assert.Null(WorkflowSettingPolicy.Due(Week(days: 0), Utc(2026, 12, 4, 8), 60)); Assert.Null(WorkflowSettingPolicy.Due(Week() with { TimeZone = null }, Utc(2026, 12, 4, 8), 60)); Assert.Null(WorkflowSettingPolicy.Due(Week(), Utc(2026, 12, 4, 8), 0));
        Assert.Equal(["name", "time_zone", "working_days"], WorkflowSettingPolicy.Missing(new WorkflowCalendarContent(null, null, [], [], null)));
    }

    [Fact]
    public void Hours_zones_and_days_must_be_readable()
    {
        Assert.Null(WorkflowSettingPolicy.Check(Week())); Assert.Null(WorkflowSettingPolicy.Check(new WorkflowCalendarContent(null, null, [], [], null)));
        foreach (var bad in new[] { Week("Fictional/Zone"), Week(spans: [new("9:00", "18:00")]), Week(spans: [new("18:00", "09:00")]), Week(spans: [new("09:00", "13:00"), new("12:00", "18:00")]), Week(spans: [new("24:00", "24:00")]), Week(spans: []), Week(days: 8),
            Week(holidays: [new(new(2027, 1, 1), null, []), new(new(2027, 1, 1), null, [])]) }) Assert.Equal("invalid_request", WorkflowSettingPolicy.Check(bad));
    }

    [Fact]
    public void Every_step_of_the_module_needs_people_and_a_time()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(); var full = new WorkflowApproversContent("FICTIONAL", [new("DECISION", [a], 480)], 240, 60, 60, b, null); Assert.Null(WorkflowSettingPolicy.Check(full, Risk)); Assert.Empty(WorkflowSettingPolicy.Missing(full, Risk));
        Assert.Equal(["step_people:DECISION", "step_duration:DECISION", "additional_duration", "escalation"], WorkflowSettingPolicy.Missing(full with { Steps = [], AdditionalMinutes = null, EscalationId = null }, Risk));
        foreach (var bad in new[] { full with { Steps = [new("OTHER", [a], 1)] }, full with { Steps = [new("DECISION", [a, a], 1)] }, full with { Steps = [new("DECISION", [a], 0)] }, full with { ReminderMinutes = WorkflowSettingPolicy.MaxReminder + 1 } }) Assert.Equal("invalid_request", WorkflowSettingPolicy.Check(bad, Risk));
    }

    // check -PASS-> extra (two people, all) -APPROVE-> the module's decision.
    internal static WorkflowContent WithExtra(Guid[] named, string mode = "ALL", int? quorum = null)
    {
        var t = WorkflowPolicy.Template(Risk);
        return t with { Name = "FICTIONAL", Risk = "STANDARD", OwnerId = Guid.NewGuid(), Nodes = [.. t.Nodes, new("extra", "APPROVAL", null, null, named.Length, named, mode, quorum, null), new("rejected", "END", null, null, null, [], null, null, "REJECTED")],
            Edges = [.. t.Edges.Where(e => e is not { From: "check", Outcome: "PASS" }), new("check", "extra", "PASS", null, null), new("extra", "step_decision", "APPROVE", null, null), new("extra", "rejected", "REJECT", null, null), new("extra", "back", "RETURN", null, null)] };
    }
    private static WorkflowPosition At(WorkflowContent c, bool waits, Guid[] authors, WorkflowVote[] votes, params WorkflowStepResult[] results) => WorkflowRuntime.Position(c, Risk, new Dictionary<string, string?>(), waits, authors, votes, results);

    [Fact]
    public void A_run_goes_only_as_far_as_its_votes_and_the_modules_own_decision()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), decider = Guid.NewGuid(), author = Guid.NewGuid(); var c = WithExtra([a, b]); Assert.Empty(WorkflowPolicy.Issues(c, Risk));
        var both = new WorkflowVote[] { new("extra", a, "APPROVE"), new("extra", b, "APPROVE") }; var decision = new WorkflowStepResult("DECISION", "APPROVE", decider, Utc(2026, 12, 4, 8));
        Assert.Equal(["extra"], At(c, true, [author], []).Active); Assert.Equal(["extra"], At(c, true, [author], [both[0]]).Active); Assert.Equal(["step_decision"], At(c, true, [author], both).Active);
        Assert.Equal(("APPROVED", (string?)null), At(c, false, [author], both, decision) is var done ? (done.Outcome, done.Code) : default); Assert.Equal("RETURNED", At(c, false, [author], both, decision with { Outcome = "RETURN" }).Outcome);
        Assert.Equal("REJECTED", At(c, true, [author], [new("extra", a, "REJECT")]).Outcome); Assert.Equal("RETURNED", At(c, true, [author], [new("extra", a, "RETURN")]).Outcome);
    }

    [Fact]
    public void A_module_that_went_on_alone_and_an_author_who_voted_block_the_run()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), author = Guid.NewGuid(); var c = WithExtra([a, b]); var decision = new WorkflowStepResult("DECISION", "APPROVE", Guid.NewGuid(), Utc(2026, 12, 4, 8));
        Assert.Equal(("BLOCKED", WorkflowRuntime.DecidedEarly), At(c, false, [author], [], decision) is var early ? (early.Outcome, early.Code) : default); Assert.Equal(("BLOCKED", WorkflowRuntime.SourceChanged), At(c, false, [author], []) is var gone ? (gone.Outcome, gone.Code) : default);
        Assert.Equal("SEPARATION_OF_DUTIES", At(c, true, [a], [new("extra", a, "APPROVE")]).Code);
        // One person is one voice: an additional decision and the module's decision by the same person do not add up.
        Assert.Equal("SEPARATION_OF_DUTIES", At(c, false, [author], [new("extra", a, "APPROVE"), new("extra", b, "APPROVE")], decision with { PersonId = a }).Code);
        Assert.Equal((2, 1, 1), (WorkflowRuntime.Needed(c.Nodes.Single(n => n.Id == "extra")), WorkflowRuntime.Needed(WithExtra([a, b], "QUORUM", 1).Nodes.Single(n => n.Id == "extra")), WorkflowRuntime.Needed(c.Nodes.Single(n => n.Id == "step_decision"))));
    }
}
