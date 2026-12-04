using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// OPEN-KNOWLEDGE: learning cards and safety culture measures (61.01), customer value (63.05) and the assistant (60.03). Real host and owned
// PostgreSQL; synthetic people and FICTIONAL content only. AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] CultureAll = [SafetyCulturePolicy.ReadPermission, SafetyCulturePolicy.RefreshPermission, LearningCardPolicy.ReadPermission, LearningCardPolicy.WritePermission, LearningCardPolicy.ApprovePermission,
        LearningCardPolicy.PublishPermission, LearningCardPolicy.VerifyPermission];
    private async Task KnowledgeActor(HttpClient c, IServiceProvider services, Guid actor, string kind, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0]; string[] owned = ["incident.", "value.", "ai."];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = kind, Permissions = [.. m.Permissions.Where(p => !owned.Any(x => p.StartsWith(x, StringComparison.Ordinal))), .. permissions] }; await Token(c);
    }

    [Fact]
    [Trait("Requirement", "OPEN-KNOWLEDGE")]
    public async Task A_learning_card_is_published_after_two_other_people_looked_at_it()
    {
        await using var host = Host(); using var c = Client(host); Guid author = Guid.NewGuid(), content = Guid.NewGuid(), privacy = Guid.NewGuid(), publisher = Guid.NewGuid(); const string path = "learning-cards";
        Task As(Guid actor) => KnowledgeActor(c, host.Services, actor, "Human", CultureAll);
        var card = new LearningCardCommand(Guid.NewGuid(), null, new("FICTIONAL lesson", "FICTIONAL text of the lesson for everybody", null)); LearningCardDto saved = null!;
        Task<HttpResponseMessage> Step(string action, DateOnly? due = null, string? result = null) => Send(c, $"{path}/{card.Id}/steps", new LearningCardStepCommand(saved.Version, action, action == "SUBMIT" ? null : "FICTIONAL recorded reason", due, result));
        await As(author); await AssertCode(await Send(c, path, card with { Content = card.Content with { Lesson = "FICTIONAL contact someone" + "@example.test" } }), HttpStatusCode.UnprocessableEntity, "suspected_personal_data");
        saved = await RiskOk<LearningCardDto>(await Send(c, path, card)); Assert.Equal("DRAFT", saved.State);
        saved = await RiskOk<LearningCardDto>(await Send(c, path, card with { ExpectedVersion = saved.Version, Content = card.Content with { Change = "FICTIONAL change of the work" } }));
        await AssertCode(await Send(c, path, card), HttpStatusCode.Conflict, "version_conflict"); saved = await RiskOk<LearningCardDto>(await Step("SUBMIT"));
        await AssertCode(await Step("APPROVE_CONTENT"), HttpStatusCode.Forbidden, "separation_of_duties"); await AssertCode(await Send(c, path, card with { ExpectedVersion = saved.Version }), HttpStatusCode.Conflict, "invalid_state");
        await As(content); saved = await RiskOk<LearningCardDto>(await Step("APPROVE_CONTENT")); await AssertCode(await Step("APPROVE_PRIVACY"), HttpStatusCode.Forbidden, "separation_of_duties");
        await As(privacy); saved = await RiskOk<LearningCardDto>(await Step("APPROVE_PRIVACY")); Assert.Equal("APPROVED", saved.State);
        await As(author); await AssertCode(await Step("PUBLISH"), HttpStatusCode.Forbidden, "separation_of_duties");
        // A reader sees nothing before the card is published, and no person afterwards.
        await KnowledgeActor(c, host.Services, Guid.NewGuid(), "Human", LearningCardPolicy.ReadPermission); Assert.Empty((await Read<LearningCardList>(c, path)).Items); Assert.Equal(HttpStatusCode.Forbidden, (await Step("PUBLISH")).StatusCode);
        await As(publisher); saved = await RiskOk<LearningCardDto>(await Step("PUBLISH")); await AssertCode(await Step("PLAN_FOLLOW_UP", DateOnly.FromDateTime(DateTime.UtcNow)), HttpStatusCode.BadRequest, "invalid_request");
        saved = await RiskOk<LearningCardDto>(await Step("PLAN_FOLLOW_UP", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(30))); await AssertCode(await Step("VERIFY_FOLLOW_UP", null, "EFFECTIVE"), HttpStatusCode.Conflict, "invalid_state");
        await KnowledgeActor(c, host.Services, Guid.NewGuid(), "Human", LearningCardPolicy.ReadPermission); var read = Assert.Single((await Read<LearningCardList>(c, path)).Items); Assert.Equal(("FICTIONAL lesson", (string?)null), (read.Content.Title, read.FollowUpText)); Assert.Empty(read.History); Assert.Empty(read.Steps);
        await KnowledgeActor(c, host.Services, Guid.NewGuid(), "AI", CultureAll); Assert.Equal(HttpStatusCode.Forbidden, (await Step("WITHDRAW")).StatusCode);
        await As(publisher); Assert.Equal("WITHDRAWN", (await RiskOk<LearningCardDto>(await Step("WITHDRAW"))).State);

        // Raw SQL on purpose: the database refuses the author without the application.
        await using var db = Db(); var id = card.Id;
        Assert.Contains("author of a learning card", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO hse."LearningCardSteps" ("TenantId","CardId","Revision","Action","State","Reason","ActorId","SavedAt") SELECT "TenantId","Id",99,'PUBLISH','PUBLISHED','FICTIONAL recorded reason',{author},"SavedAt" FROM hse."LearningCards" WHERE "Id"={id}
            """, Ct))).Message);
        Assert.Contains("CK_LearningCard_People", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE hse."LearningCards" SET "PublishedBy"={author} WHERE "Id"={id}""", Ct))).Message);
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == id).ToArrayAsync(Ct)));
    }

    [Fact]
    [Trait("Requirement", "OPEN-KNOWLEDGE")]
    public async Task Culture_measures_need_the_method_and_ten_named_reporters_and_ignore_confidential_reports()
    {
        await using var host = Host(); using var c = Client(host); const string path = "safety-culture-pulse"; var now = DateTimeOffset.UtcNow; var (start, end) = SafetyCulturePolicy.LastPeriod(1, DateOnly.FromDateTime(now.UtcDateTime));
        DateTimeOffset inside = new(start.AddDays(3).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero); Task As(params string[] permissions) => KnowledgeActor(c, host.Services, Guid.NewGuid(), "Human", permissions);
        async Task Reports(int count, string mode)
        {
            await using var db = Db();
            for (var i = 0; i < count; i++) db.SafetyEvents.Add(new() { TenantId = SeedVessel.TenantId, VesselId = SeedVessel.Id, Id = Guid.NewGuid(), EventNo = "SE-SYNTH-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), State = SafetyEventPolicy.Submitted,
                ReportingMode = mode, Category = "NEAR_MISS", Hash = new string('a', 64), ReportedBy = mode == SafetyEventPolicy.Named ? Guid.NewGuid() : null, CreatedAt = inside, SavedAt = inside, SubmittedAt = inside });
            await db.SaveChangesAsync(Ct);
        }
        await using (var db = Db())
        {
            db.LearningCards.Add(new() { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), State = LearningCardPolicy.Published, Title = "FICTIONAL lesson", Lesson = "FICTIONAL text of the lesson", ContentReviewedBy = Guid.NewGuid(), PrivacyReviewedBy = Guid.NewGuid(), PublishedBy = Guid.NewGuid(),
                PublishedAt = inside, FollowUpText = "FICTIONAL check", FollowUpDue = end.AddDays(-1), FollowUpPlannedBy = Guid.NewGuid(), FollowUpResult = "NOT_EFFECTIVE", FollowUpVerifiedBy = Guid.NewGuid(), ActorId = Guid.NewGuid(), SavedAt = now });
            await db.SaveChangesAsync(Ct);
        }
        await Reports(9, SafetyEventPolicy.Named); await Reports(30, SafetyEventPolicy.Confidential); CultureRefreshCommand refresh(Guid rule) => new(Guid.NewGuid(), rule);
        await As(SafetyCulturePolicy.ReadPermission, SafetyCulturePolicy.RefreshPermission); Assert.Equal("rule_not_approved", (await Read<CulturePulseDto>(c, path)).Blocker);
        await AssertCode(await Send(c, path + "/refresh", refresh(Guid.NewGuid())), HttpStatusCode.UnprocessableEntity, "rule_not_approved");
        var rule = await OpenRule(c, host.Services, CompanyRulePolicy.Culture); await AssertCode(await Send(c, path + "/refresh", refresh(Guid.NewGuid())), HttpStatusCode.Conflict, "rule_changed");

        // Nine named reporters and thirty confidential reports: no value and no reason.
        var small = await RiskOk<CulturePulseDto>(await Send(c, path + "/refresh", refresh(rule.Id))); var none = Assert.Single(small.Snapshots); Assert.Equal(("UNAVAILABLE", (int?)null, (int?)null, (decimal?)null), (none.State, none.Submissions, none.Published, none.FollowUpPercent)); Assert.True(small.CanRefresh);
        await Reports(1, SafetyEventPolicy.Named); var full = await RiskOk<CulturePulseDto>(await Send(c, path + "/refresh", refresh(rule.Id)));
        var shown = Assert.Single(full.Snapshots); Assert.Equal(("AVAILABLE", (int?)10, (int?)1, (decimal?)100m, 1L), (shown.State, shown.Submissions, shown.Published, shown.FollowUpPercent, shown.RuleRevision)); Assert.Equal((start, end), (shown.PeriodStart, shown.PeriodEnd));
        await AssertCode(await Send(c, path + "/refresh", refresh(rule.Id)), HttpStatusCode.Conflict, "period_already_published");
        await As(SafetyCulturePolicy.ReadPermission); Assert.False((await Read<CulturePulseDto>(c, path)).CanRefresh); Assert.Equal(HttpStatusCode.Forbidden, (await Send(c, path + "/refresh", refresh(rule.Id))).StatusCode);
        await As(); Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/" + path, Ct)).StatusCode);
        await using var check = Db(); await Assert.ThrowsAsync<Npgsql.PostgresException>(() => check.Database.ExecuteSqlAsync($"""UPDATE hse."SafetyCultureSnapshots" SET "Submissions"=99""", Ct));
    }

    [Fact]
    [Trait("Requirement", "OPEN-KNOWLEDGE")]
    public async Task Customer_value_compares_only_confirmed_measurements_of_the_same_method()
    {
        await using var host = Host(); using var c = Client(host); const string path = "customer-value"; string[] all = [CustomerValuePolicy.ReadPermission, CustomerValuePolicy.WritePermission, CustomerValuePolicy.VerifyPermission];
        Guid measurer = Guid.NewGuid(), reviewer = Guid.NewGuid(); Task As(Guid actor) => KnowledgeActor(c, host.Services, actor, "Human", all); var month = new DateOnly(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
        ValueMeasurementCommand measure(Guid rule, string phase, int back, int part, int total, string name = "TASK_SUCCESS") => new(Guid.NewGuid(), rule, name, "SHIP", phase, month.AddMonths(-back), new(part, total, null), "FICTIONAL observation list", null);
        await As(measurer); var empty = await Read<CustomerValueDto>(c, path); Assert.Null(empty.Method); Assert.Empty(empty.Results); Assert.False(empty.CanMeasure);
        await AssertCode(await Send(c, path + "/measurements", measure(Guid.NewGuid(), "BASELINE", 3, 6, 10)), HttpStatusCode.UnprocessableEntity, "rule_not_approved");
        var rule = await OpenRule(c, host.Services, CompanyRulePolicy.Value); var start = await Read<CustomerValueDto>(c, path); Assert.All(start.Results, r => Assert.Equal(("NOT_MEASURED", (decimal?)null, (decimal?)null), (r.State, r.Baseline, r.Delta)));
        await AssertCode(await Send(c, path + "/measurements", measure(rule.Id, "BASELINE", 3, 6, 10, "ADOPTION")), HttpStatusCode.UnprocessableEntity, "measure_not_defined");
        await AssertCode(await Send(c, path + "/measurements", measure(rule.Id, "CURRENT", 0, 6, 10)), HttpStatusCode.UnprocessableEntity, "period_not_finished"); await AssertCode(await Send(c, path + "/measurements", measure(rule.Id, "CURRENT", 1, 11, 10)), HttpStatusCode.BadRequest, "invalid_request");
        async Task<ValueMeasurementDto> Add(ValueMeasurementCommand m) => await RiskOk<ValueMeasurementDto>(await Send(c, path + "/measurements", m));
        Task<HttpResponseMessage> Review(ValueMeasurementDto m, string result) => Send(c, $"{path}/measurements/{m.Id}/review", new ValueReviewCommand(m.Version, result, "FICTIONAL recorded reason"));
        var before = await Add(measure(rule.Id, "BASELINE", 3, 6, 10)); var after = await Add(measure(rule.Id, "CURRENT", 1, 9, 10)); var nothing = await Add(measure(rule.Id, "CURRENT", 2, 0, 0)); Assert.Null(nothing.Value);
        await AssertCode(await Review(before, "CONFIRMED"), HttpStatusCode.Forbidden, "separation_of_duties");
        await As(reviewer); await AssertCode(await Review(nothing, "CONFIRMED"), HttpStatusCode.UnprocessableEntity, "no_value_to_confirm"); await RiskOk<ValueMeasurementDto>(await Review(nothing, "REJECTED"));
        before = await RiskOk<ValueMeasurementDto>(await Review(before, "CONFIRMED")); await AssertCode(await Review(before, "REJECTED"), HttpStatusCode.Conflict, "invalid_state");
        async Task<ValueResultDto> Result() => (await Read<CustomerValueDto>(c, path)).Results.Single(r => r is { Measure: "TASK_SUCCESS", Mode: "SHIP" });
        Assert.Equal("NOT_MEASURED", (await Result()).State); await RiskOk<ValueMeasurementDto>(await Review(after, "CONFIRMED"));
        var result = await Result(); Assert.Equal(("COMPARABLE", (decimal?)60m, (decimal?)90m, (decimal?)30m), (result.State, result.Baseline, result.Current, result.Delta));
        // A new method version makes the old numbers visible but no longer comparable.
        await OpenRule(c, host.Services, CompanyRulePolicy.Value); Assert.Equal(("NOT_COMPARABLE", (decimal?)null), ((await Result()).State, (await Result()).Delta)); await AssertCode(await Send(c, path + "/measurements", measure(rule.Id, "CURRENT", 1, 9, 10)), HttpStatusCode.Conflict, "rule_changed");
        await KnowledgeActor(c, host.Services, Guid.NewGuid(), "AI", all); Assert.False((await Read<CustomerValueDto>(c, path)).CanReview); Assert.Equal(HttpStatusCode.Forbidden, (await Review(after, "CONFIRMED")).StatusCode);
        await KnowledgeActor(c, host.Services, Guid.NewGuid(), "Human"); Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/" + path, Ct)).StatusCode);
        await using var db = Db(); var id = after.Id; await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE governance."ValueMeasurements" SET "Value"=1 WHERE "Id"={id}""", Ct));
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == id).ToArrayAsync(Ct)));
    }
}
