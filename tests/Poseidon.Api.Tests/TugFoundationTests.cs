using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;
namespace Poseidon.Api.Tests;

// Real isolated PostgreSQL/API + synthetic authentication only. Signed-provider proof belongs
// to the separately provisioned real-host browser gate, never these injected identities.
public sealed partial class DirectoryWorkspaceTests
{
    private Vessel Tug => seed.Vessels.First(v => v.TenantId == SeedVessel.TenantId && v.Kind == VesselKind.Tug);
    private string TugUrl => $"tug-jobs?vessel={Tug.Id}";
    private TugSaveCommand Draft() => new(Guid.NewGuid(), null, new(AssistedVessel: "FICTIONAL assisted vessel", RequiredBollardPull: "45.01"));
    [Fact]
    public async Task Tug_receipt_returns_its_exact_revision_after_update_restart_and_revocation_reauthorizes() {
        var cmd = Draft(); var key = Guid.NewGuid().ToString(); TugRequestDto initial;
        using (var host = Host(tugRead:true, tugWrite:true)) {
            using var c = Client(host); await Token(c);
            var r = await Send(c, TugUrl, cmd, key); Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            initial = (await r.Content.ReadFromJsonAsync<TugRequestDto>(Ct))!;
            Assert.Matches(@"^RMK-\d{4}-\d{4,}$", initial.JobNumber); Assert.True(initial.Version > 0); Assert.Null(initial.Inputs.RequestedEnd);
            var update = cmd with { BaseVersion = initial.Version, Inputs = cmd.Inputs with { RequiredBollardPull = "46.02" } };
            Assert.Equal(HttpStatusCode.OK, (await Send(c, $"tug-jobs/{cmd.ClientId}?vessel={Tug.Id}", update, update:true)).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await Send(c, $"tug-jobs/{cmd.ClientId}?vessel={Tug.Id}", update, update:true)).StatusCode);
        }
        using (var host = Host(tugRead:true, tugWrite:true)) {
            using var c = Client(host); await Token(c);
            var replay = await (await Send(c, TugUrl, cmd, key)).Content.ReadFromJsonAsync<TugRequestDto>(Ct);
            Assert.True(replay!.Replayed); Assert.Equal(initial.Version, replay.Version); Assert.Equal(initial.Revision, replay.Revision);
            Assert.Equal("45.01", replay.Inputs.RequiredBollardPull);
            Assert.Equal(HttpStatusCode.Conflict, (await Send(c, TugUrl, cmd with { Inputs = new() }, key)).StatusCode);
        }
        using var revoked = Host(tugRead:true); using var retry = Client(revoked); await Token(retry);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(retry, TugUrl, cmd, key)).StatusCode);
        await using var db = Db(); Assert.Equal(2, await db.TugJobRevisions.CountAsync(r => r.JobId == cmd.ClientId, Ct));
        Assert.Single(await db.CommandReceipts.Where(r => r.Key == key).ToArrayAsync(Ct));
    }
    // UAT-QA-016: a new job reads RMK-<year>-NNNN, sequential per tenant and year. Concurrent creations either commit a distinct number
    // or are refused 409 version_conflict (serialization failure or the unique (TenantId, JobNumber) index); the retry with the same
    // idempotency key takes the next free number. No two jobs ever share a number and no GUID number is given.
    [Fact]
    [Trait("Requirement", "UAT-QA-016")]
    public async Task Tug_job_numbers_are_sequential_per_tenant_and_year_and_concurrent_creation_never_shares_a_number() {
        using var host = Host(tugRead:true, tugWrite:true); using var c = Client(host); await Token(c);
        await using (var before = Db()) Assert.DoesNotContain(await before.TugJobs.Select(j => j.JobNumber).ToArrayAsync(Ct), n => n.StartsWith("TUG-", StringComparison.Ordinal));
        var first = (await (await Send(c, TugUrl, Draft(), Guid.NewGuid().ToString())).Content.ReadFromJsonAsync<TugRequestDto>(Ct))!;
        var match = System.Text.RegularExpressions.Regex.Match(first.JobNumber, @"^RMK-(\d{4})-(\d{4,})$"); Assert.True(match.Success, first.JobNumber);
        var year = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var start = TugJobNumbers.Sequence(first.JobNumber, year)!.Value;
        var commands = Enumerable.Range(0, 4).Select(_ => (Command: Draft(), Key: Guid.NewGuid().ToString())).ToArray();
        var answers = await Task.WhenAll(commands.Select(x => Send(c, TugUrl, x.Command, x.Key)));
        var numbers = new List<string>();
        for (var i = 0; i < commands.Length; i++) {
            var answer = answers[i];
            for (var attempt = 0; answer.StatusCode == HttpStatusCode.Conflict && attempt < 5; attempt++) {
                Assert.Contains("version_conflict", await answer.Content.ReadAsStringAsync(Ct));
                answer = await Send(c, TugUrl, commands[i].Command, commands[i].Key);
            }
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            numbers.Add((await answer.Content.ReadFromJsonAsync<TugRequestDto>(Ct))!.JobNumber);
        }
        Assert.All(numbers, n => Assert.Matches($@"^RMK-{year:0000}-\d{{4,}}$", n));
        Assert.Equal(numbers.Count, numbers.Distinct().Count());
        Assert.All(numbers, n => Assert.True(TugJobNumbers.Sequence(n, year) > start, n));
        await using var db = Db();
        var stored = await db.TugJobs.Where(j => j.JobNumber.StartsWith("RMK-")).GroupBy(j => new { j.TenantId, j.JobNumber }).Where(g => g.Count() > 1).CountAsync(Ct);
        Assert.Equal(0, stored);
        // A synthetic seed job of a vessel with a code too long for 40 characters reads a cut, still unique number.
        Assert.Equal("RMK-SYN-FICT-1", TugJobNumbers.Synthetic("FICT-1", Guid.Empty));
        var a = TugJobNumbers.Synthetic(new string('A', 64), Guid.Parse("11111111-2222-3333-4444-555555555555"));
        var b = TugJobNumbers.Synthetic(new string('A', 64), Guid.Parse("99999999-2222-3333-4444-555555555555"));
        Assert.Equal((40, 40), (a.Length, b.Length)); Assert.NotEqual(a, b);
    }
    [Fact]
    public async Task Trusted_modes_filter_before_search_paging_direct_reads_and_tug_context_denies_ship_or_other_tenant() {
        using var ship = Host(crossMode:false, tugRead:true); using var s = Client(ship);
        s.DefaultRequestHeaders.Add("X-Role", "Tug Master");
        Assert.Equal(HttpStatusCode.Forbidden, (await s.GetAsync("/api/v1/tug-command", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.GetAsync($"/api/v1/vessels/{Tug.Id}", Ct)).StatusCode);
        var shipPage = await s.GetFromJsonAsync<PageDto<VesselDto>>("/api/v1/vessels?limit=1&kind=Tug", Ct); Assert.Empty(shipPage!.Items); Assert.False(shipPage.HasMore);
        using var tug = Host(tugMode:true, crossMode:false, tugRead:true, search:true); using var c = Client(tug);
        var ships = await c.GetFromJsonAsync<PageDto<SearchItemDto>>("/api/v1/workspace/search?q=" + SeedVessel.Code, Ct);
        Assert.Empty(ships!.Items);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/vessels/{SeedVessel.Id}/regulatory-profile", Ct)).StatusCode);
        var other = seed.Vessels.First(v => v.TenantId != Tug.TenantId);
        foreach (var id in new[] { SeedVessel.Id, other.Id }) Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/tug-command?vessel={id}", Ct)).StatusCode);
        using var scoped = Host(manage:false, read:false, tugMode:true, crossMode:false, tugRead:true); using var onlyShipGrant = Client(scoped);
        Assert.Equal(HttpStatusCode.NotFound, (await onlyShipGrant.GetAsync($"/api/v1/tug-job-board?vessel={Tug.Id}", Ct)).StatusCode);
    }
    [Fact]
    public async Task Board_uses_committed_inputs_without_inventing_assignments_readiness_or_plan_and_compares_entered_boundaries() {
        using var host = Host(tugRead:true, tugWrite:true); using var c = Client(host); await Token(c);
        var time = new DateTimeOffset(2026,11,1,12,0,0,TimeSpan.Zero);
        var first = Draft() with { Inputs = new(RequestedStart:time, RequestedEnd:time.AddHours(1), Priority:"High", RequiredBollardPull:"45.01") };
        var second = Draft() with { Inputs = new(RequestedStart:time.AddHours(1), RequestedEnd:time.AddHours(2), Priority:"High") };
        Assert.Equal(HttpStatusCode.OK, (await Send(c,TugUrl,first)).StatusCode); Assert.Equal(HttpStatusCode.OK, (await Send(c,TugUrl,second)).StatusCode);
        var b = await c.GetFromJsonAsync<PageDto<TugBoardRow>>($"/api/v1/tug-job-board?vessel={Tug.Id}&priority=High", Ct);
        var row = b!.Items.Single(r => r.Request.Id == first.ClientId);
        Assert.Equal("45.01", row.Request.Inputs.RequiredBollardPull); Assert.Empty(row.AssignedTugs); Assert.Null(row.AvailableBollardPull);
        Assert.Equal("Unknown",row.Readiness); Assert.Equal("Unknown",row.Conflict); Assert.Contains("NoApprovedPlan",row.PlannedTimeSource);
        Assert.Contains(row.DeclaredComparisons,x=>x.JobId == second.ClientId && x.Relation == "BoundaryTouch");
        Assert.Contains("AssignmentCoverageUnavailable",row.BlockingReasons);
    }
    [Fact]
    public async Task Invalid_keys_duplicate_members_owner_time_precision_and_query_multiplicity_leave_no_receipts() {
        using var host = Host(tugRead:true,tugWrite:true); using var c = Client(host); await Token(c);
        foreach (var x in new TugRequestInputs[] { new(RequiredBollardPull:"0.001"), new(JobType:"Ready"), new(RequiredTugCount:0), new(AssistedVesselImo:"9074720"), new(RequestedStart:DateTimeOffset.UnixEpoch,RequestedEnd:DateTimeOffset.UnixEpoch.AddTicks(-1)) })
            Assert.Equal(HttpStatusCode.BadRequest,(await Send(c,TugUrl,Draft() with {Inputs=x})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await Send(c,TugUrl,Draft() with {Inputs=new(RequestOwner:Guid.NewGuid())})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await Send(c,TugUrl + $"&vessel={Tug.Id}",Draft())).StatusCode);
        var id = Guid.NewGuid();
        foreach (var body in new[] { $"{{\"clientId\":\"{id}\",\"baseVersion\":null,\"inputs\":{{\"priority\":\"High\",\"priority\":\"Normal\"}}}}", $"{{\"clientId\":\"{id}\",\"inputs\":{{\"requestedStart\":\"2026-11-01T12:00:00\"}}}}", $"{{\"clientId\":\"{id}\",\"actorId\":\"spoofed\",\"inputs\":{{}}}}" }) {
            using var msg = new HttpRequestMessage(HttpMethod.Post,"/api/v1/"+TugUrl) {Content=new StringContent(body,Encoding.UTF8,"application/json")}; msg.Headers.Add("Idempotency-Key",Guid.NewGuid().ToString());
            var r = await c.SendAsync(msg,Ct); Assert.Equal(HttpStatusCode.BadRequest,r.StatusCode); Assert.DoesNotContain("spoofed",await r.Content.ReadAsStringAsync(Ct));
        }
        await using var db=Db(); Assert.Empty(await db.CommandReceipts.ToArrayAsync(Ct));
    }
    [Fact]
    public async Task Required_owner_is_provisioned_and_revocation_denies_exact_retry_without_personal_data() {
        var cmd = Draft() with { Inputs = new(RequestOwner:Guid.Parse("91c26eb5-cf16-4553-981d-1c275358c535")) }; var key=Guid.NewGuid().ToString();
        using(var host=Host(tugRead:true,tugWrite:true,tugOwner:true)) { using var c=Client(host); await Token(c); Assert.Equal(HttpStatusCode.OK,(await Send(c,TugUrl,cmd,key)).StatusCode); }
        using var revoked=Host(tugRead:true,tugWrite:true); using var retry=Client(revoked); await Token(retry);
        Assert.Equal(HttpStatusCode.Forbidden,(await Send(retry,TugUrl,cmd,key)).StatusCode);
    }
    [Fact]
    public async Task Concurrent_duplicates_commit_once_and_receipt_failure_rolls_back_job_revision_and_audit() {
        using var host=Host(tugRead:true,tugWrite:true); using var a=Client(host); using var b=Client(host); await Token(a);await Token(b);
        var cmd=Draft();var key=Guid.NewGuid().ToString(); var replies=await Task.WhenAll(Send(a,TugUrl,cmd,key),Send(b,TugUrl,cmd,key));
        Assert.Contains(replies,r=>r.StatusCode==HttpStatusCode.OK); Assert.All(replies,r=>Assert.Contains(r.StatusCode,new[]{HttpStatusCode.OK,HttpStatusCode.Conflict}));
        Assert.Equal(HttpStatusCode.OK,(await Send(a,TugUrl,cmd,key)).StatusCode);
        await using(var db=Db()) {Assert.Single(await db.TugJobRevisions.Where(r=>r.JobId==cmd.ClientId).ToArrayAsync(Ct));}
        await Sql("CREATE TRIGGER reject_tug_receipt BEFORE INSERT ON core.\"CommandReceipts\" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();");
        // PO UAT U-02: a rejected write that is not a stale version (here a trigger RAISE, SQLSTATE P0001) is service_unavailable (503), never version_conflict.
        var fail=Draft(); var failedKey=Guid.NewGuid().ToString(); var response=await Send(a,TugUrl,fail,failedKey); Assert.Equal(HttpStatusCode.ServiceUnavailable,response.StatusCode);
        await using(var db=Db()) { Assert.False(await db.TugJobs.AnyAsync(j=>j.Id==fail.ClientId,Ct)); Assert.False(await db.TugJobRevisions.AnyAsync(r=>r.JobId==fail.ClientId,Ct)); Assert.False(await db.CommandReceipts.AnyAsync(r=>r.Key==failedKey,Ct)); Assert.DoesNotContain(await db.AuditEvents.ToArrayAsync(Ct),e=>e.ResourceId==fail.ClientId); }
        await Sql("DROP TRIGGER reject_tug_receipt ON core.\"CommandReceipts\";"); Assert.Equal(HttpStatusCode.OK,(await Send(a,TugUrl,fail,failedKey)).StatusCode);
    }
    [Fact]
    public async Task Tug_audit_has_scope_revision_role_source_and_withholds_free_text_and_receipt_secrets() {
        using var host=Host(tugRead:true,tugWrite:true); using var c=Client(host); await Token(c); var cmd=Draft(); var key=Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.OK,(await Send(c,TugUrl,cmd,key)).StatusCode);
        await using var db=Db();var rows=await db.AuditEvents.Where(e=>e.ResourceId==cmd.ClientId).ToArrayAsync(Ct);
        var write=Assert.Single(rows,e=>e.EntityType==nameof(TugJob));Assert.Equal(Tug.Id,write.VesselId); Assert.NotNull(write.RoleContext); Assert.Equal("WebCommand",write.Source); Assert.Equal(1,write.AfterRevision);
        Assert.All(rows,e=> {Assert.DoesNotContain(cmd.Inputs.AssistedVessel!,e.ChangeSummary??"");Assert.DoesNotContain(key,e.ChangeSummary??"");});
        await using var security = new SecurityEventWriter(new DbContextOptionsBuilder<SecurityEventWriter>().UseNpgsql(postgres.GetConnectionString()).Options);
        Assert.Contains(await security.Set<SecurityEvent>().ToArrayAsync(Ct),e=>e.Action=="TugSave"&&e.Result=="Attempted");
    }
    [Fact]
    [Trait("Requirement", "OP-05")]
    public async Task Fleet_tug_job_list_reads_every_tug_in_scope_with_entered_facts_only_and_closed_keys() {
        using var host = Host(tugRead:true, tugWrite:true); using var c = Client(host); await Token(c);
        var time = new DateTimeOffset(2026,11,2,8,0,0,TimeSpan.Zero);
        var job = Draft() with { Inputs = new(AssistedVessel:"FICTIONAL OP05 assisted", RequestedStart:time, Priority:"High") };
        Assert.Equal(HttpStatusCode.OK, (await Send(c,TugUrl,job)).StatusCode);
        var all = (await c.GetFromJsonAsync<TugFleetJobPageDto>("/api/v1/tug-jobs", Ct))!;
        var row = Assert.Single(all.Items, i => i.Id == job.ClientId);
        Assert.Equal((Tug.Id, Tug.Code, Tug.Name, "Draft", "High"), (row.VesselId, row.VesselCode, row.VesselName, row.State, row.Priority));
        Assert.Contains(all.Fleet, v => v.Id == Tug.Id && v.Kind == "Tug" && v.CanWrite);
        Assert.All(all.Fleet, v => Assert.Equal("Tug", v.Kind)); Assert.DoesNotContain(all.Fleet, v => v.Id == SeedVessel.Id);
        Assert.True(all.CanWrite); Assert.Empty(all.Coverage);
        // A filter is the same rows of that tug; an unknown, a ship or another tenant's tug is one generic 404.
        var one = (await c.GetFromJsonAsync<TugFleetJobPageDto>($"/api/v1/tug-jobs?vesselId={Tug.Id}&state=Draft&priority=High&q=OP05", Ct))!;
        Assert.Equal(row, Assert.Single(one.Items, i => i.Id == job.ClientId)); Assert.All(one.Items, i => Assert.Equal(Tug.Id, i.VesselId));
        var other = seed.Vessels.First(v => v.TenantId != Tug.TenantId);
        foreach (var id in new[] { Guid.NewGuid(), SeedVessel.Id, other.Id })
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/tug-jobs?vesselId={id}", Ct)).StatusCode);
        foreach (var bad in new[] { "vessel=" + Tug.Id, "vesselId=x", "state=Ready", "priority=Top", "tenantId=" + Tug.TenantId })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/tug-jobs?" + bad, Ct)).StatusCode);
        // A read-only tug reader lists the same rows and may create nowhere.
        using var readOnly = Host(tugRead:true); using var r = Client(readOnly); await Token(r);
        var read = (await r.GetFromJsonAsync<TugFleetJobPageDto>("/api/v1/tug-jobs", Ct))!;
        Assert.Contains(read.Items, i => i.Id == job.ClientId); Assert.False(read.CanWrite); Assert.All(read.Fleet, v => Assert.False(v.CanWrite));
        using var ship = Host(crossMode:false); using var s = Client(ship); await Token(s);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.GetAsync("/api/v1/tug-jobs", Ct)).StatusCode);
    }
}
