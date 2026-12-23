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

// SCREENS-CARGO on the actual host and real PostgreSQL (Integration via DirectoryWorkspaceTests). AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] CargoRead = [CargoCasePolicy.ReadPermission, CargoCasePolicy.DetailPermission, CargoCasePolicy.LogisticsPermission];
    private static readonly string[] CargoAll = [.. CargoRead, CargoCasePolicy.WritePermission, CargoObservationPolicy.RecordPermission, CargoClassificationPolicy.VerifyPermission, CargoObservationPolicy.ReviewPermission,
        CargoCasePolicy.RetractionPermission, CargoCasePolicy.ResponsePermission];
    private void CargoActor(IServiceProvider services, Guid actor, string kind, params string[] permissions) {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = kind, Permissions = [.. m.Permissions.Except(CargoAll).Except(VoyageAll).Except(["file.read"]), .. permissions] };
    }
    private static CargoContent Cargo1(string code = "FICTIONAL-C1", Guid? voyage = null, Guid? document = null) => new(code, "FICTIONAL cargo name", CargoCasePolicy.Packaged, "FICTIONAL shipper", null,
        new(null, null, null, [], "UNKNOWN", "UNKNOWN", null, null, null, null, null, "FICTIONAL remark", [new("FLASH_POINT", null, "CELSIUS", "MISSING")], [new("GROSS", "0.5", "FICTIONAL unit")], [new("FICTIONAL package", null)],
            document == null ? [] : [new("DECLARATION", "FICTIONAL-DGD", null, null, null, null, document, null, null, null, null, null)]), new(voyage, "FICTIONAL position", [new("UNKNOWN", "FICTIONAL-UNIT", "FICTIONAL-SEAL", null)]));

    [Fact]
    public async Task Cargo_file_keeps_gaps_visible_and_no_review_makes_it_ready()
    {
        await using var host = Host(); using var client = Client(host); Guid writer = Guid.NewGuid(), observer = Guid.NewGuid(), reviewer = Guid.NewGuid();
        async Task As(Guid actor) { CargoActor(host.Services, actor, "Human", CargoAll); await Token(client); }
        var path = VesselPath(SeedVessel.Id) + "/cargo-cases"; var draft = new CargoCaseCommand(Guid.NewGuid(), null, Cargo1()); var item = $"{path}/{draft.Id}"; CrewCommandOutcome saved = null!;
        CargoStateCommand act(string action, string? cause = null) => new(saved.Version, action, cause, action == "SUBMIT" ? null : "FICTIONAL reason text"); CargoReviewCommand review(string result) => new(saved.Version, result, "FICTIONAL review reason");
        await As(writer);
        var bad = draft.Content with { Details = draft.Content.Details with { UnNumber = "UN0001" } }; Assert.Contains("validation_failed", await Refused(client, path, draft with { Content = bad }, HttpStatusCode.BadRequest));
        var container = draft.Content with { Logistics = new(null, null, [new("ISO6346", "CSQU3054384", null, null)]) }; Assert.Contains("validation_failed", await Refused(client, path, draft with { Content = container }, HttpStatusCode.BadRequest));
        saved = await Accepted(client, path, draft); Assert.Contains("duplicate_code", await Refused(client, path, draft with { Id = Guid.NewGuid() }, HttpStatusCode.Conflict));
        Assert.Contains("invalid_transition", await Refused(client, item + "/observations", new CargoObservationCommand(Guid.NewGuid(), saved.Version, "MARKING", "CORRECT", "FICTIONAL marks were seen", DateTimeOffset.UtcNow.AddHours(-1), null), HttpStatusCode.Conflict));
        saved = await Accepted(client, item + "/state", act("SUBMIT")); Assert.Contains("invalid_transition", await Refused(client, path, draft with { ExpectedVersion = saved.Version }, HttpStatusCode.Conflict));
        var row = Assert.Single((await Read<CargoCaseList>(client, path)).Items);
        Assert.Equal(("SUBMITTED", 1L, "UNKNOWN", "UNRESOLVED", (string?)null), (row.State, row.VersionNo, row.Result, row.Applicability, row.Classification)); Assert.Contains("unNumber", row.MissingFields); Assert.Contains("DOCUMENT_PACKING_CERTIFICATE", row.MissingFields);
        Assert.Contains("separation_of_duties", await Refused(client, item + "/classification-review", review("INCONCLUSIVE"), HttpStatusCode.Forbidden));

        await As(observer); var first = new CargoObservationCommand(Guid.NewGuid(), saved.Version, "MARKING", "CORRECT", "FICTIONAL marks were seen", DateTimeOffset.UtcNow.AddHours(-1), null);
        Assert.Contains("validation_failed", await Refused(client, item + "/observations", first with { Kind = "EQUIPMENT" }, HttpStatusCode.BadRequest));
        saved = await Accepted(client, item + "/observations", first);
        Assert.Contains("separation_of_duties", await Refused(client, $"{item}/observations/{first.Id}/review", review("FAIL"), HttpStatusCode.Forbidden));

        await As(reviewer); var check = $"{item}/observations/{first.Id}/review";
        // Without a rule set of the company the positive steps are refused for the right person as well and leave the file unknown.
        CargoReviewCommand good(string result) => review(result) with { RuleId = Guid.NewGuid(), Answers = [new("FICTIONAL", "YES", null)] };
        foreach (var (step, result, code) in new[] { (item + "/classification-review", "VERIFIED", "rule_not_approved"), (check, "PASS", "rule_not_approved"), (check, "NOT_APPLICABLE", "cargo_observation_not_met") })
            Assert.Contains(code, await Refused(client, step, good(result), HttpStatusCode.UnprocessableEntity));
        saved = await Accepted(client, item + "/classification-review", review("INCONCLUSIVE")); Assert.Equal("UNKNOWN", (await Read<CargoCaseView>(client, item)).Case.Result);
        Assert.Contains("invalid_transition", await Refused(client, item + "/classification-review", review("REJECTED"), HttpStatusCode.Conflict));
        saved = await Accepted(client, check, review("FAIL")); var failed = await Read<CargoCaseView>(client, item); Assert.Equal("NOT_READY", failed.Case.Result); Assert.Contains("CONTROL_FAILED", failed.Case.Reasons);

        // Neither a correction of the observation nor a corrected declaration by its author writes the failure away.
        await As(observer); saved = await Accepted(client, item + "/observations", first with { Id = Guid.NewGuid(), ExpectedVersion = saved.Version, Supersedes = first.Id }); Assert.Equal("NOT_READY", (await Read<CargoCaseView>(client, item)).Case.Result);
        Assert.Contains("invalid_transition", await Refused(client, item + "/observations", first with { Id = Guid.NewGuid(), ExpectedVersion = saved.Version, Supersedes = first.Id }, HttpStatusCode.Conflict));
        await As(writer); saved = await Accepted(client, item + "/state", act("CORRECT")); saved = await Accepted(client, path, draft with { ExpectedVersion = saved.Version }); saved = await Accepted(client, item + "/state", act("SUBMIT"));
        var corrected = await Read<CargoCaseView>(client, item); Assert.Equal((2L, "NOT_READY", (string?)null), (corrected.Case.VersionNo, corrected.Case.Result, corrected.Case.Classification)); Assert.Equal(2, corrected.Observations!.Length);
        Assert.Contains("separation_of_duties", await Refused(client, item + "/classification-review", review("REJECTED"), HttpStatusCode.Forbidden));
        await using var audit = Db(); Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await audit.AuditEvents.Where(e => e.ResourceId == draft.Id).ToArrayAsync(Ct)));
    }

    [Fact]
    public async Task Cargo_retraction_needs_a_second_person_and_the_database_refuses_authors_and_positive_results()
    {
        await using var host = Host(); using var client = Client(host); Guid writer = Guid.NewGuid(), requester = Guid.NewGuid(), verifier = Guid.NewGuid();
        async Task As(Guid actor) { CargoActor(host.Services, actor, "Human", CargoAll); await Token(client); }
        var path = VesselPath(SeedVessel.Id) + "/cargo-cases"; var draft = new CargoCaseCommand(Guid.NewGuid(), null, Cargo1()); var item = $"{path}/{draft.Id}"; CrewCommandOutcome saved = null!;
        CargoStateCommand act(string action, string? cause = null) => new(saved.Version, action, cause, action == "SUBMIT" ? null : "FICTIONAL reason text");
        await As(writer); saved = await Accepted(client, path, draft); saved = await Accepted(client, item + "/state", act("SUBMIT"));
        await As(requester); Assert.Contains("validation_failed", await Refused(client, item + "/state", act("REQUEST_RETRACTION"), HttpStatusCode.BadRequest)); saved = await Accepted(client, item + "/state", act("REQUEST_RETRACTION", "DUPLICATE"));
        foreach (var author in new[] { writer, requester }) { await As(author); Assert.Contains("separation_of_duties", await Refused(client, item + "/retraction-review", act("ACCEPT_RETRACTION"), HttpStatusCode.Forbidden)); }
        await As(verifier); saved = await Accepted(client, item + "/retraction-review", act("REJECT_RETRACTION")); Assert.Equal("SUBMITTED", (await Read<CargoCaseView>(client, item)).Case.State);
        await As(requester); saved = await Accepted(client, item + "/state", act("REQUEST_RETRACTION", "WRONG_VESSEL")); await As(verifier); saved = await Accepted(client, item + "/retraction-review", act("ACCEPT_RETRACTION"));
        var retracted = await Read<CargoCaseView>(client, item); Assert.Equal(("RETRACTED", "WRONG_VESSEL"), (retracted.Case.State, retracted.Case.RetractionCause)); Assert.Contains(retracted.History, r => r.Content != null);
        Assert.Contains("invalid_transition", await Refused(client, item + "/retraction-review", act("REJECT_RETRACTION"), HttpStatusCode.Conflict));

        // Raw SQL on purpose: the database refuses the same steps without the application.
        await using var db = Db(); async Task Rejected(FormattableString sql, string message) => Assert.Contains(message, (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync(sql, Ct))).Message);
        await Rejected($"""UPDATE cargo."CargoCaseRevisions" SET "Reason"='changed reason' WHERE "CaseId"={draft.Id}""", "immutable");
        foreach (var author in new[] { writer, requester }) {
            await Rejected($"""
                INSERT INTO cargo."CargoCaseRevisions" ("TenantId","CaseId","Revision","VesselId","VersionNo","State","Action","Reason","ActorId","SavedAt")
                SELECT "TenantId","Id",99,"VesselId",1,'RETRACTED','ACCEPT_RETRACTION','FICTIONAL reason text',{author},"SavedAt" FROM cargo."CargoCases" WHERE "Id"={draft.Id}
                """, "wrote this cargo declaration");
            await Rejected($"""
                INSERT INTO cargo."CargoReviews" ("TenantId","CaseId","Revision","VesselId","VersionNo","Result","Reason","ActorId","SavedAt")
                SELECT "TenantId","Id",99,"VesselId",1,'INCONCLUSIVE','FICTIONAL reason text',{author},"SavedAt" FROM cargo."CargoCases" WHERE "Id"={draft.Id}
                """, "wrote this cargo declaration");
        }
        await Rejected($"""
            INSERT INTO cargo."CargoReviews" ("TenantId","CaseId","Revision","VesselId","VersionNo","Result","Reason","ActorId","SavedAt")
            SELECT "TenantId","Id",99,"VesselId",1,'VERIFIED','FICTIONAL reason text',{Guid.NewGuid()},"SavedAt" FROM cargo."CargoCases" WHERE "Id"={draft.Id}
            """, "CK_CargoReview_Values");
    }

    [Fact]
    public async Task Cargo_parts_and_links_follow_the_rights_of_the_reader()
    {
        await using var host = Host(); using var client = Client(host); var writer = Guid.NewGuid(); var start = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-2); string[] links = [.. CargoAll, .. VoyageAll, "file.read"];
        CdActor(host.Services, writer); await Token(client); var document = (await CdCreate(client)).Id;
        CargoActor(host.Services, writer, "Human", links); await Token(client); var root = VesselPath(SeedVessel.Id);
        var voyage = new VoyageCommand(Guid.NewGuid(), null, new("FICTIONAL-CV", "FICTIONAL port A", "FICTIONAL port B", start, start.AddDays(5), null)); var sailing = await Accepted(client, root + "/voyages", voyage);
        sailing = await Accepted(client, $"{root}/voyages/{voyage.Id}/state", new VoyageStateCommand(sailing.Version, "PLAN", null));
        var path = root + "/cargo-cases"; var draft = new CargoCaseCommand(Guid.NewGuid(), null, Cargo1(voyage: voyage.Id, document: document)); var item = $"{path}/{draft.Id}";
        Assert.Contains("linked_resource_unavailable", await Refused(client, path, draft with { Content = Cargo1(voyage: Guid.NewGuid()) }, HttpStatusCode.BadRequest)); var saved = await Accepted(client, path, draft);
        var full = await Read<DangerousGoodsResponseView>(client, root + "/dangerous-goods-response"); Assert.Equal(document, Assert.Single(full.Documents).Id); Assert.True(full.HumanCoordinationRequired); Assert.Contains("EMS_CONTENT_MISSING", full.MissingSources);

        // Without the link rights the targets disappear, and a save that would drop them is refused.
        CargoActor(host.Services, writer, "Human", CargoAll); await Token(client); var hidden = (await Read<CargoCaseView>(client, item)).Case;
        Assert.Null(hidden.Content.Logistics!.VoyageId); Assert.Null(hidden.Content.Details!.Documents[0].DocumentId); Assert.True(hidden.LinksWithheld); Assert.False(hidden.CanEdit);
        Assert.Contains("linked_resource_unavailable", await Refused(client, path, draft with { ExpectedVersion = saved.Version, Content = Cargo1() }, HttpStatusCode.Conflict));
        CargoActor(host.Services, Guid.NewGuid(), "Human", CargoCasePolicy.ReadPermission); await Token(client); var core = await Read<CargoCaseView>(client, item);
        Assert.Null(core.Case.Content.Details); Assert.Null(core.Case.Content.Logistics); Assert.Null(core.Observations); Assert.Null(core.ClassificationReviews); Assert.DoesNotContain("unNumber", core.Case.MissingFields); Assert.Contains("DECLARATION_INCOMPLETE", core.Case.Reasons);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/" + root + "/dangerous-goods-response", Ct)).StatusCode);

        // A file of a voyage that is under way stays open.
        CargoActor(host.Services, writer, "Human", links); await Token(client); saved = await Accepted(client, item + "/state", new CargoStateCommand(saved.Version, "SUBMIT", null, null));
        sailing = await Accepted(client, $"{root}/voyages/{voyage.Id}/actuals", new VoyageActualCommand(sailing.Version, "DEPARTURE", start.AddHours(1), null)); var close = new CargoStateCommand(saved.Version, "CLOSE", null, "FICTIONAL cargo was discharged");
        Assert.Contains("cargo_operation_active", await Refused(client, item + "/state", close, HttpStatusCode.Conflict)); await Accepted(client, $"{root}/voyages/{voyage.Id}/actuals", new VoyageActualCommand(sailing.Version, "ARRIVAL", start.AddHours(9), null));
        saved = await Accepted(client, item + "/state", close); Assert.Equal("UNKNOWN", (await Read<CargoCaseView>(client, item)).Case.Result); Assert.Empty((await Read<DangerousGoodsResponseView>(client, root + "/dangerous-goods-response")).Items);
        await Accepted(client, item + "/state", new CargoStateCommand(saved.Version, "REOPEN", null, "FICTIONAL second part of the cargo"));
    }

    [Fact]
    [Trait("Requirement", "OPEN-KNOWLEDGE")]
    public async Task Cargo_file_becomes_ready_with_the_company_rule_and_named_people_and_unknown_again_with_a_new_rule()
    {
        await using var host = Host(); using var client = Client(host); Guid writer = Guid.NewGuid(), observer = Guid.NewGuid(), reviewer = Guid.NewGuid(); string[] all = [.. CargoAll, .. VoyageAll];
        async Task As(Guid actor, string[]? permissions = null) { CargoActor(host.Services, actor, "Human", permissions ?? all); await Token(client); }
        await As(writer); var root = VesselPath(SeedVessel.Id); var path = root + "/cargo-cases"; var start = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(1);
        var voyage = new VoyageCommand(Guid.NewGuid(), null, new("FICTIONAL-CR", "FICTIONAL port A", "FICTIONAL port B", start, start.AddDays(5), null)); await Accepted(client, root + "/voyages", voyage);
        var ends = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10); CargoDocument paper(string purpose) => new(purpose, "FICTIONAL-" + purpose, null, null, null, ends, null, null, null, null, null, null);
        var plain = Cargo1("FICTIONAL-R1", voyage.Id); var complete = plain with { DeclaredAt = DateTimeOffset.UtcNow.AddHours(-3), Details = plain.Details with { UnNumber = "0000", ProperShippingName = "FICTIONAL NAME", ClassCode = "FICTIONAL", PackingGroup = "NOT_ASSIGNED",
            MarinePollutant = "NO", HazardCategory = "FICTIONAL", ResponsibleRole = "FICTIONAL role", Packages = [new("FICTIONAL package", 2)], Documents = [.. new[] { "DECLARATION", "CLASSIFICATION", "PACKING_CERTIFICATE", "MANIFEST", "STOWAGE_PLAN", "EMS", "MFAG" }.Select(paper)] } };
        var example = CompanyRuleFixtures.Example(CompanyRulePolicy.Cargo); var small = example with { Items = [.. example.Items.Select(i => i with { Required = i.Area is CompanyRulePolicy.CargoClassification or "SEGREGATION" or "EQUIPMENT" })] };
        RuleAnswer[] answers(string area, string answer = "YES") => [.. small.Items.Where(i => i.Area == area).Select(i => new RuleAnswer(i.Key, answer, answer == "YES" ? null : "FICTIONAL explanation"))];
        var draft = new CargoCaseCommand(Guid.NewGuid(), null, complete); var item = $"{path}/{draft.Id}"; var saved = await Accepted(client, path, draft); saved = await Accepted(client, item + "/state", new CargoStateCommand(saved.Version, "SUBMIT", null, null));
        Assert.Equal((0, "UNKNOWN"), ((await Read<CargoCaseView>(client, item)).Case.MissingFields.Length, (await Read<CargoCaseView>(client, item)).Case.Result));

        var rule = await OpenRule(client, host.Services, CompanyRulePolicy.Cargo, small); var listed = await Read<CargoCaseList>(client, path); Assert.Equal(rule.Id, listed.Rule!.Id); Assert.DoesNotContain("CARGO_RULE_SET_MISSING", listed.MissingSources);
        Assert.Equal(["UNKNOWN", "ATTENTION", "FAIL", "PASS"], listed.Outcomes.Single(o => o.Kind == "EQUIPMENT").Outcomes);
        CargoReviewCommand positive(string result, string area, string answer = "YES") => new(saved.Version, result, "FICTIONAL review reason", rule.Id, answers(area, answer));
        await As(observer); var checks = new Dictionary<string, Guid>();
        foreach (var kind in new[] { "SEGREGATION", "EQUIPMENT" }) { checks[kind] = Guid.NewGuid(); saved = await Accepted(client, item + "/observations", new CargoObservationCommand(checks[kind], saved.Version, kind, kind == "EQUIPMENT" ? "PASS" : "NOT_APPLICABLE", "FICTIONAL check on board", DateTimeOffset.UtcNow.AddHours(-1), null)); }
        Assert.Contains("separation_of_duties", await Refused(client, $"{item}/observations/{checks["EQUIPMENT"]}/review", positive("PASS", "EQUIPMENT"), HttpStatusCode.Forbidden));

        await As(reviewer); string classify = item + "/classification-review", equipment = $"{item}/observations/{checks["EQUIPMENT"]}/review", segregation = $"{item}/observations/{checks["SEGREGATION"]}/review";
        Assert.Contains("rule_changed", await Refused(client, classify, positive("VERIFIED", CompanyRulePolicy.CargoClassification) with { RuleId = Guid.NewGuid() }, HttpStatusCode.Conflict));
        Assert.Contains("cargo_questions_open", await Refused(client, classify, positive("VERIFIED", CompanyRulePolicy.CargoClassification, "UNKNOWN"), HttpStatusCode.UnprocessableEntity));
        Assert.Contains("cargo_observation_not_met", await Refused(client, segregation, positive("PASS", "SEGREGATION"), HttpStatusCode.UnprocessableEntity));
        saved = await Accepted(client, classify, positive("VERIFIED", CompanyRulePolicy.CargoClassification)); saved = await Accepted(client, equipment, positive("PASS", "EQUIPMENT")); Assert.Equal("UNKNOWN", (await Read<CargoCaseView>(client, item)).Case.Result);
        saved = await Accepted(client, segregation, positive("NOT_APPLICABLE", "SEGREGATION", "NOT_APPLICABLE")); var ready = await Read<CargoCaseView>(client, item);
        Assert.Equal(("READY", "APPLICABLE", "VERIFIED"), (ready.Case.Result, ready.Case.Applicability, ready.Case.Classification)); Assert.Empty(ready.Case.Reasons); Assert.NotNull(ready.Case.ValidUntil); Assert.Equal(rule.Id, Assert.Single(ready.ClassificationReviews!).Rule!.Id);
        Assert.Contains("invalid_transition", await Refused(client, classify, positive("VERIFIED", CompanyRulePolicy.CargoClassification), HttpStatusCode.Conflict));
        // An acceptance can be taken back by a reviewer, and the earlier decision stays visible. It is not given a second time: a new check is needed.
        saved = await Accepted(client, equipment, new CargoReviewCommand(saved.Version, "FAIL", "FICTIONAL extinguisher was empty")); var back = await Read<CargoCaseView>(client, item); Assert.Equal("NOT_READY", back.Case.Result); Assert.Contains("CONTROL_FAILED", back.Case.Reasons);
        var taken = back.Observations!.Single(o => o.Id == checks["EQUIPMENT"]); Assert.Equal(("FAIL", "PASS"), (taken.Review!.Result, Assert.Single(taken.EarlierReviews).Result)); Assert.Contains("invalid_transition", await Refused(client, equipment, positive("PASS", "EQUIPMENT"), HttpStatusCode.Conflict));
        await As(observer); var again = Guid.NewGuid(); saved = await Accepted(client, item + "/observations", new CargoObservationCommand(again, saved.Version, "EQUIPMENT", "PASS", "FICTIONAL extinguisher was replaced", DateTimeOffset.UtcNow.AddMinutes(-1), checks["EQUIPMENT"]));
        await As(reviewer); Assert.Equal("NOT_READY", (await Read<CargoCaseView>(client, item)).Case.Result); saved = await Accepted(client, $"{item}/observations/{again}/review", positive("PASS", "EQUIPMENT")); Assert.Equal("READY", (await Read<CargoCaseView>(client, item)).Case.Result);
        // A reader without voyage rights cannot tell whether the voyage is open, so the result stays unknown for that reader.
        await As(Guid.NewGuid(), CargoAll); Assert.Equal(("UNKNOWN", "VOYAGE_NOT_CONFIRMED"), ((await Read<CargoCaseView>(client, item)).Case.Result, Assert.Single((await Read<CargoCaseView>(client, item)).Case.Reasons)));

        // A new version of the rule set takes the result away until people decided again, and it can name other people.
        var named = small with { Title = "FICTIONAL second rule set", Mandates = [new(CompanyRulePolicy.PermissionHolder, null, [CompanyRulePolicy.AcceptPass, CompanyRulePolicy.AcceptNotApplicable]), new("master", null, [CompanyRulePolicy.ConfirmClassification])] };
        await As(reviewer); rule = await OpenRule(client, host.Services, CompanyRulePolicy.Cargo, named); var later = (await Read<CargoCaseView>(client, item)).Case; Assert.Equal("UNKNOWN", later.Result); Assert.Contains("CARGO_RULE_CHANGED", later.Reasons);
        Assert.Contains("cargo_mandate_required", await Refused(client, classify, positive("VERIFIED", CompanyRulePolicy.CargoClassification), HttpStatusCode.Forbidden)); Assert.False((await Read<CargoCaseList>(client, path)).Rights.ConfirmClassification);
        saved = await Accepted(client, classify, new CargoReviewCommand(saved.Version, "REJECTED", "FICTIONAL review reason")); Assert.Equal("NOT_READY", (await Read<CargoCaseView>(client, item)).Case.Result);

        // Raw SQL on purpose: the database refuses a positive review on a replaced rule without the application.
        await using var db = Db(); var id = draft.Id; var old = listed.Rule.Id;
        Assert.Contains("not approved", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO cargo."CargoReviews" ("TenantId","CaseId","Revision","VesselId","VersionNo","Result","Reason","ActorId","SavedAt","RuleId","RuleRevision","AnswersJson")
            SELECT "TenantId","Id",99,"VesselId",1,'VERIFIED','FICTIONAL reason text',{Guid.NewGuid()},"SavedAt",{old},1,'[]' FROM cargo."CargoCases" WHERE "Id"={id}
            """, Ct))).Message);
        // The same for the current rule with the number of another version.
        var current = rule.Id; Assert.Contains("not approved", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO cargo."CargoReviews" ("TenantId","CaseId","Revision","VesselId","VersionNo","Result","Reason","ActorId","SavedAt","RuleId","RuleRevision","AnswersJson")
            SELECT "TenantId","Id",99,"VesselId",1,'VERIFIED','FICTIONAL reason text',{Guid.NewGuid()},"SavedAt",{current},999,'[]' FROM cargo."CargoCases" WHERE "Id"={id}
            """, Ct))).Message);
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == id).ToArrayAsync(Ct)));
    }

    // 62.03 paragraph 154. A linked document counts while it is in force; withdrawn, superseded and unpublished ones do not.
    [Fact]
    [Trait("Requirement", "OPEN-KNOWLEDGE")]
    public async Task Required_papers_need_a_known_end_and_a_linked_document_in_force()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-cargo-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var peer = new ScanPeer("stream: OK\0"); await using var host = FileHost(root, peer.Port); using var client = Client(host); var writer = Guid.NewGuid(); var day = DateOnly.FromDateTime(DateTime.UtcNow); var path = VesselPath(SeedVessel.Id) + "/cargo-cases";
            await OpenRule(client, host.Services, CompanyRulePolicy.Cargo); var published = await PublishedDocument(client, host.Services, "FICTIONAL declaration"); CdActor(host.Services, Guid.NewGuid()); await Token(client); var unpublished = (await CdCreate(client)).Id;
            CargoActor(host.Services, writer, "Human", [.. CargoAll, "file.read"]); await Token(client); CargoDocument dated = new("DECLARATION", "FICTIONAL-DGD", null, null, null, day.AddDays(10), null, null, null, null, null, null), other = dated with { Purpose = "CLASSIFICATION" };
            CargoCaseCommand draft(string code, params CargoDocument[] papers) { var c = Cargo1(code); return new(Guid.NewGuid(), null, c with { Details = c.Details with { Documents = papers } }); }
            async Task<string[]> Reasons(string code, params CargoDocument[] papers) { var d = draft(code, papers); await Accepted(client, path, d); return [.. (await Read<CargoCaseView>(client, $"{path}/{d.Id}")).Case.Reasons.Where(r => r.StartsWith("REQUIRED_PAPER", StringComparison.Ordinal))]; }
            Assert.Empty(await Reasons("FICTIONAL-P1", dated, other)); Assert.Equal(["REQUIRED_PAPER_DATE_UNKNOWN"], await Reasons("FICTIONAL-P2", dated, other with { ValidUntil = null })); Assert.Empty(await Reasons("FICTIONAL-P3", dated, other with { ValidUntil = null, NoExpiry = true }));
            Assert.Equal(["REQUIRED_PAPER_NOT_CURRENT"], await Reasons("FICTIONAL-P4", dated with { DocumentId = unpublished }, other)); Assert.Empty(await Reasons("FICTIONAL-P5", dated with { DocumentId = published }, other));
            // A paper cannot be issued in the future, and it cannot have an end date and none.
            foreach (var wrong in new[] { dated with { IssuedOn = day.AddDays(2) }, dated with { NoExpiry = true } }) Assert.Contains("validation_failed", await Refused(client, path, draft("FICTIONAL-P6", wrong, other), HttpStatusCode.BadRequest));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Cargo_steps_need_a_human_membership_a_ship_and_the_right_of_the_step()
    {
        await using var host = Host(); using var client = Client(host); var path = VesselPath(SeedVessel.Id) + "/cargo-cases"; var draft = new CargoCaseCommand(Guid.NewGuid(), null, Cargo1()); var item = $"{path}/{draft.Id}";
        foreach (var kind in new[] { "AI", "Service" }) {
            CargoActor(host.Services, Guid.NewGuid(), kind, CargoAll); await Token(client); var machine = draft with { Id = Guid.NewGuid(), Content = Cargo1("FICTIONAL-" + kind.ToUpperInvariant()) }; var own = await Accepted(client, path, machine);
            foreach (var (step, body) in new (string, object)[] { ("state", new CargoStateCommand(own.Version, "SUBMIT", null, null)), ("retraction-review", new CargoStateCommand(own.Version, "ACCEPT_RETRACTION", null, "FICTIONAL reason text")),
                ("classification-review", new CargoReviewCommand(own.Version, "INCONCLUSIVE", "FICTIONAL reason text")), ("observations", new CargoObservationCommand(Guid.NewGuid(), own.Version, "MARKING", "UNKNOWN", "FICTIONAL marks were seen", DateTimeOffset.UtcNow.AddHours(-1), null)) })
                await Refused(client, $"{path}/{machine.Id}/{step}", body, HttpStatusCode.Forbidden);
            var rights = (await Read<CargoCaseList>(client, path)).Rights; Assert.Equal((true, false, false, false, false, false), (rights.Write, rights.Submit, rights.Observe, rights.VerifyClassification, rights.ReviewObservation, rights.VerifyRetraction));
        }
        CargoActor(host.Services, Guid.NewGuid(), "Human", CargoAll); await Token(client); await Accepted(client, path, draft);
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id;
        foreach (var other in new[] { foreign, Tug.Id }) {
            foreach (var list in new[] { "/cargo-cases", "/dangerous-goods-response" }) Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/" + VesselPath(other) + list, Ct)).StatusCode);
            await Refused(client, VesselPath(other) + "/cargo-cases", draft with { Id = Guid.NewGuid() }, HttpStatusCode.NotFound);
        }
        CargoActor(host.Services, Guid.NewGuid(), "Human", CargoRead); await Token(client); await Refused(client, path, draft with { Id = Guid.NewGuid() }, HttpStatusCode.Forbidden);
        await Refused(client, item + "/retraction-review", new CargoStateCommand(1, "ACCEPT_RETRACTION", null, "FICTIONAL reason text"), HttpStatusCode.Forbidden);
        CargoActor(host.Services, Guid.NewGuid(), "Human"); await Token(client); Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/" + path, Ct)).StatusCode);
    }

    [Fact]
    public async Task Cargo_screens_list_a_file_of_unknown_form_under_packaged_and_bulk()
    {
        await using var host = Host(); using var client = Client(host); CargoActor(host.Services, Guid.NewGuid(), "Human", CargoAll); await Token(client); var path = VesselPath(SeedVessel.Id) + "/cargo-cases";
        foreach (var form in new[] { "UNKNOWN", "PACKAGED", "SOLID_BULK" }) await Accepted(client, path, new CargoCaseCommand(Guid.NewGuid(), null, Cargo1("FICTIONAL-" + form) with { Form = form }));
        async Task<CommandSectionDto> Section(string screen, string key) => (await Read<CommandDashboardDto>(client, $"command-dashboards/{screen}?vesselId={SeedVessel.Id}")).Sections.Single(s => s.Key == key);
        Assert.Equal(3, (await Section("cargo-applicability", "cargo_cases")).Total); Assert.Equal(CommandDashboards.NotConfigured, (await Section("cargo-applicability", "cargo_rules")).State);
        Assert.Equal(["FICTIONAL-PACKAGED", "FICTIONAL-UNKNOWN"], (await Section("imdg-control", "cargo_packaged")).Rows.Select(r => r.Reference).Order());
        Assert.Equal(["FICTIONAL-SOLID_BULK", "FICTIONAL-UNKNOWN"], (await Section("bulk-cargo-readiness", "cargo_bulk")).Rows.Select(r => r.Reference).Order());
        Assert.Equal(3, (await Section("dangerous-goods-response", "cargo_response")).Total); Assert.Equal(CommandDashboards.NotConfigured, (await Section("dangerous-goods-response", "cargo_response_content")).State);
    }

    [Fact]
    public async Task Cargo_fixture_is_add_missing_and_seeds_only_drafts()
    {
        for (var run = 0; run < 2; run++) {
            await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty, new("system:cargo-fixture", "System", "cargo-fixture-" + run), administrativeImport: true);
            await using var tx = await db.Database.BeginTransactionAsync(Ct); await CargoRecordFixtures.AddMissingAsync(db, [SeedVessel, Tug], Ct); await tx.CommitAsync(Ct);
        }
        await using var check = Db(); Assert.Equal(("DRAFT", "UNKNOWN", 0L), await check.CargoCases.Select(c => new ValueTuple<string, string, long>(c.State, c.Form, c.VersionNo)).SingleAsync(Ct));
        Assert.Empty(await check.CargoObservations.ToArrayAsync(Ct)); Assert.Empty(await check.CargoReviews.ToArrayAsync(Ct));
        await using var host = Host(); using var client = Client(host); CargoActor(host.Services, Guid.NewGuid(), "Human", CargoRead); await Token(client);
        Assert.Null(Assert.Single((await Read<CargoCaseList>(client, VesselPath(SeedVessel.Id) + "/cargo-cases")).Items).Content.Details!.UnNumber);
    }
}
