using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT4-NOTIFY (58.01 Rev3 PL-033/PL-034/PL-045/PL-S08): a decision on a submitted record leaves one in-app notice for its
// preparer, written in the same audited transaction as the decision. Real host, antiforgery and owned PostgreSQL; FICTIONAL only.
public sealed partial class DirectoryWorkspaceTests
{
    private const string NoticeReason = "FICTIONAL return reason that must stay on the record";

    [Fact]
    [Trait("Requirement", "UAT4-NOTIFY")]
    public async Task A_returned_permit_leaves_one_notice_for_its_preparer_that_only_they_read_and_mark_read()
    {
        await using var host = Host(); using var c = Client(host);
        var author = Guid.NewGuid(); var approver = Guid.NewGuid();
        var (risk, _) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        await OpenRule(c, host.Services, CompanyRulePolicy.PtwWorkTypes);
        async Task As(Guid actor, params string[] permissions) { HseActor(host.Services, actor, [.. RiskPermissions, .. permissions]); await Token(c); }
        async Task<InboxNoticePageDto> Inbox(string query = "") => (await c.GetFromJsonAsync<InboxNoticePageDto>("/api/v1/me/notices" + query, Ct))!;
        var now = DateTimeOffset.UtcNow;
        var content = new PermitContent("HOT_WORK", "FICTIONAL notice job", "FICTIONAL notice deck", null, "FICTIONAL scope", now.AddMinutes(-30), now.AddHours(6), risk.Id,
            [new(author, "PERFORMER"), new(author, "SUPERVISOR")], "NO", "NO", [new(Guid.NewGuid(), "FICTIONAL hazard", null, [new(Guid.NewGuid(), "FICTIONAL control", true, "YES")])]);

        await As(author, PtwPermissions);
        var draft = await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-NTC-" + Guid.NewGuid().ToString("N")[..6], content)));
        var submitted = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/steps"), new PermitStepCommand(draft.Version, draft.Hash, "SUBMIT", null, null)));
        // Submitting one's own record tells nobody; the author's inbox is empty.
        Assert.Equal(0, (await Inbox()).UnreadCount);

        await As(approver, PtwDecisionPermissions);
        var key = Guid.NewGuid().ToString();
        var returned = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{submitted.Id}/steps"), new PermitStepCommand(submitted.Version, submitted.Hash, "RETURN", NoticeReason, null), key));
        Assert.Equal("RETURNED", returned.State);
        // A replay of the same command (same receipt) changes no state and adds no notice.
        Assert.Equal(HttpStatusCode.OK, (await Send(c, PtwPath($"/{submitted.Id}/steps"), new PermitStepCommand(submitted.Version, submitted.Hash, "RETURN", NoticeReason, null), key)).StatusCode);
        // The deciding person is never told about their own decision.
        Assert.Empty((await Inbox()).Items);

        await As(author, PtwPermissions);
        var raw = await c.GetStringAsync("/api/v1/me/notices", Ct);
        Assert.DoesNotContain(NoticeReason, raw, StringComparison.Ordinal);
        Assert.DoesNotContain(approver.ToString("D"), raw, StringComparison.OrdinalIgnoreCase);
        var page = await Inbox();
        var notice = Assert.Single(page.Items);
        Assert.Equal((1, WorkflowNoticePolicy.Returned, WorkflowNoticePolicy.WorkPermit, (Guid?)submitted.Id, "RETURNED", false),
            (page.UnreadCount, notice.Topic, notice.RecordKind, notice.RecordId, notice.RecordState, notice.Masked));
        Assert.Equal($"/app/ptw-center?vessel={SeedVessel.Id:D}&permit={submitted.Id:D}", notice.Href);
        Assert.Null(notice.ReadAt);
        await using (var db = Db())
            Assert.Equal(1, await db.InboxNotices.CountAsync(n => n.RecordId == submitted.Id, Ct));

        // Another person can neither see nor mark it.
        await As(approver, PtwDecisionPermissions);
        await AssertCode(await Send(c, $"me/notices/{notice.Id}/read", new { }), HttpStatusCode.NotFound, "resource_not_found");

        // PL-045: the first read time is kept; a repeat is accepted and changes nothing.
        await As(author, PtwPermissions);
        var read = await RiskOk<InboxNoticeDto>(await Send(c, $"me/notices/{notice.Id}/read", new { }));
        Assert.NotNull(read.ReadAt);
        var again = await RiskOk<InboxNoticeDto>(await Send(c, $"me/notices/{notice.Id}/read", new { }));
        Assert.Equal(read.ReadAt, again.ReadAt);
        Assert.Equal(0, (await Inbox()).UnreadCount);
        Assert.Empty((await Inbox("?unread=true")).Items);
        await AssertCode(await Send(c, $"me/notices/{notice.Id}/read", new { note = "x" }), HttpStatusCode.BadRequest, "invalid_request");
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/me/notices?recipient=" + approver, Ct)).StatusCode);
    }
}
