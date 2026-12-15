using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// OFF-07 (RAD-001-AC5) "maintenance record completed locally, sent on reconnect": the offline statement replays only as an
// immutable completion REQUEST pending review; the execution state never changes (D-STATE-01 open), a server change since
// the device base is a MaterialConflict in the conflict center, and the pending list is value-free and vessel scoped.
// FICTIONAL policy references only. Authored; PostgreSQL execution DEFERRED (no Docker in this session).
public sealed partial class DirectoryWorkspaceTests
{
    private static WorkOrderOfflineCapture CompletionCaptured(WorkOrderOfflineContextDto e,Guid? predecessor=null)=>new(Guid.NewGuid(),e.WorkOrderId,e.KeyId,e.DeviceId,
        e.PolicyVersion,e.PolicyDigest,e.SourceVersion,WorkOrderCompletionRequestRules.CompletionOperation,e.BaseVersion,e.ServerTime,180,null,PredecessorCommandId:predecessor);
    private string CompletionRequestsPath(Guid workOrder,Guid? vessel=null)=>$"/api/v1/work-order-offline/{workOrder:D}/completion-requests?vesselId={vessel??SeedVessel.Id:D}";
    private static WorkOrderOfflineResult OfflineResult(string json)=>JsonSerializer.Deserialize<WorkOrderOfflineResult>(json,new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    [Fact]
    [Trait("Requirement","RAD-001-AC5")]
    public async Task Offline_completion_after_offline_evidence_is_recorded_once_as_a_pending_review_request_and_never_changes_the_execution_state() {
        var clock=new DailyOfflineClock();var engineer=Guid.NewGuid();await using var host=WorkOrderOfflineHost(clock,engineer);using var c=Client(host);
        host.Services.GetRequiredService<WorkOrderOfflineSettings>().Policy!.AllowCompletionRequest=true;
        var started=await InProgressWorkOrder(c,host.Services,engineer);
        var e=await EnrollWorkOrderOffline(c,started.WorkOrderId);Assert.True(e.CompletionRequestAllowed);
        var evidence=WorkOrderCaptured(e,new([new("FICTIONAL-VIB","4.2","mm/s")],[],[],"FICTIONAL offline work done"));
        using(var first=await DeliverWorkOrder(c,e,evidence))Assert.Equal("Committed",OfflineResult(await first.Content.ReadAsStringAsync(Ct)).Result);
        // The device's own committed evidence is the base of its completion: no self-conflict.
        var completion=CompletionCaptured(e,evidence.CommandId);
        using var response=await DeliverWorkOrder(c,e,completion);Assert.Equal(HttpStatusCode.OK,response.StatusCode);var bytes=await response.Content.ReadAsStringAsync(Ct);
        var outcome=OfflineResult(bytes);Assert.Equal("CompletionRequested",outcome.Result);
        using(var retry=await DeliverWorkOrder(c,e,completion))Assert.Equal(bytes,await retry.Content.ReadAsStringAsync(Ct));
        await AssertCode(await DeliverWorkOrder(c,e,completion with{OffsetMinutes=120}),HttpStatusCode.Conflict,"offline_command_reused");
        var view=await ExecutionView(c,started.WorkOrderId);Assert.Equal("IN_PROGRESS",view.Current!.State);Assert.Null(view.Current.SubmittedAt);Assert.Null(view.Current.VerifiedAt);
        await using(var db=Db()) {
            var request=Assert.Single(await db.WorkOrderCompletionRequests.Where(r=>r.WorkOrderId==started.WorkOrderId).ToArrayAsync(Ct));
            Assert.Equal("PENDING_REVIEW",request.State);Assert.Equal("OfflineCapturedUnverified",request.Provenance);Assert.Equal("IN_PROGRESS",request.ExecutionState);
            Assert.Equal("EVIDENCE_PRESENT_PENDING_HUMAN_REVIEW",request.Evaluation);Assert.Equal(evidence.CommandId,request.PredecessorCommandId);
            Assert.Equal(WorkOrderCompletionRequestRules.CompletionOperation,(await db.WorkOrderOfflineOutcomes.SingleAsync(o=>o.CommandId==completion.CommandId,Ct)).Operation);
            Assert.Equal(1,await db.WorkOrderExecutionRevisions.CountAsync(r=>r.WorkOrderId==started.WorkOrderId && r.Transition=="EVIDENCE",Ct));
            Assert.Equal(0,await db.WorkOrderExecutionRevisions.CountAsync(r=>r.WorkOrderId==started.WorkOrderId && r.Transition=="SUBMIT",Ct));
        }
        await Token(c);
        var sync=new{vesselId=SeedVessel.Id,operations=new[]{new{operationId=completion.CommandId,domain="WorkOrderEvidence",resourceId=started.WorkOrderId,
            payloadDigest=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(completion,new JsonSerializerOptions(JsonSerializerDefaults.Web)))))}}};
        using(var reconciled=await Send(c,"sync/operations",sync)) {
            var result=(await reconciled.Content.ReadFromJsonAsync<SyncOperationsResultDto>(Ct))!;
            Assert.Equal("Recorded",Assert.Single(result.Items).State);Assert.Equal("CompletionRequested",result.Items[0].Result);
        }
        using(var listed=await c.GetAsync(CompletionRequestsPath(started.WorkOrderId),Ct)) {
            Assert.Equal(HttpStatusCode.OK,listed.StatusCode);var text=await listed.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain(engineer.ToString("D"),text);Assert.DoesNotContain("FICTIONAL-VIB",text);
            var list=JsonSerializer.Deserialize<WorkOrderCompletionRequestListDto>(text,new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            var item=Assert.Single(list.Items);Assert.True(item.RequestedByMe);Assert.False(item.ExecutionChangedSince);Assert.Equal("REQUEST_PENDING_REVIEW_NOT_COMPLETION",list.Qualification);
        }
        // The online human SUBMIT path is unchanged; afterwards the request shows the execution moved on.
        var current=await ExecutionView(c,started.WorkOrderId);
        var submitted=await ExecutionOk(await ExecutionTransition(c,current.Current!,"SUBMIT",current.Current!.EvidenceHash));Assert.Equal("EVIDENCE_SUBMITTED",submitted.State);
        var after=(await c.GetFromJsonAsync<WorkOrderCompletionRequestListDto>(CompletionRequestsPath(started.WorkOrderId),Ct))!;
        Assert.True(Assert.Single(after.Items).ExecutionChangedSince);Assert.Equal("PENDING_REVIEW",after.Items[0].State);
        await using var audit=Db();
        var events=JsonSerializer.Serialize(await audit.AuditEvents.Where(a=>a.ResourceId==started.WorkOrderId).ToArrayAsync(Ct));
        Assert.DoesNotContain("FICTIONAL-VIB",events);Assert.DoesNotContain(e.PolicyDigest,events);
    }

    [Fact]
    [Trait("Requirement","RAD-001-AC5")]
    [Trait("Requirement","RAD-002-AC2")]
    public async Task Completion_against_a_work_order_already_submitted_online_is_a_material_conflict_resolved_only_by_keeping_the_server_record() {
        var clock=new DailyOfflineClock();var engineer=Guid.NewGuid();await using var host=WorkOrderOfflineHost(clock,engineer);using var c=Client(host);
        host.Services.GetRequiredService<WorkOrderOfflineSettings>().Policy!.AllowCompletionRequest=true;
        var started=await InProgressWorkOrder(c,host.Services,engineer);
        var e=await EnrollWorkOrderOffline(c,started.WorkOrderId);
        var withEvidence=await ExecutionOk(await Send(c,ExecutionPath(started.WorkOrderId,"/evidence"),new WorkOrderExecutionEvidenceCommand(started.WorkOrderId,started.Version,started.Revision,
            new([new("FICTIONAL-PRESSURE","7.1","bar")],[],[])),update:true));
        await ExecutionOk(await ExecutionTransition(c,withEvidence,"SUBMIT",withEvidence.EvidenceHash));
        var completion=CompletionCaptured(e);
        using var response=await DeliverWorkOrder(c,e,completion);var conflict=OfflineResult(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("MaterialConflict",conflict.Result);
        var center=(await c.GetFromJsonAsync<SyncConflictPageDto>("/api/v1/sync/conflicts?vesselId="+SeedVessel.Id,Ct))!;
        Assert.Contains(center.Items,i=>i.Source=="workOrderEvidence" && i.CommandId==completion.CommandId && i.State=="Open" && i.ResourceKind==WorkOrderCompletionRequestRules.CompletionOperation); // OFF-07 QA: completion vs evidence kind
        var detail=(await c.GetFromJsonAsync<WorkOrderOfflineConflictDto>("/api/v1/"+WorkOrderOfflinePath(started.WorkOrderId,e.Id,"conflicts/"+completion.CommandId),Ct))!;
        Assert.Equal(WorkOrderCompletionRequestRules.CompletionOperation,detail.Operation);Assert.Equal("EVIDENCE_SUBMITTED",detail.CurrentState);Assert.Equal(new[]{"keepServer"},detail.Choices);
        var again=CompletionCaptured(e) with{BaseVersion=detail.CurrentVersion,ParentCommandId=completion.CommandId,ExpectedServerVersion=detail.CurrentVersion,Choice="useCaptured",ReasonCode="INPUT_CORRECTED"};
        await AssertCode(await DeliverWorkOrder(c,e,again),HttpStatusCode.Conflict,"offline_conflict_changed");
        var keep=again with{CommandId=Guid.NewGuid(),Choice="keepServer",ReasonCode="CURRENT_SERVER_RETAINED"};
        using(var kept=await DeliverWorkOrder(c,e,keep))Assert.Equal("ServerRetained",OfflineResult(await kept.Content.ReadAsStringAsync(Ct)).Result);
        center=(await c.GetFromJsonAsync<SyncConflictPageDto>("/api/v1/sync/conflicts?vesselId="+SeedVessel.Id,Ct))!;
        Assert.Contains(center.Items,i=>i.CommandId==completion.CommandId && i.State=="Resolved");
        await using var db=Db();Assert.False(await db.WorkOrderCompletionRequests.AnyAsync(r=>r.WorkOrderId==started.WorkOrderId,Ct));
        Assert.Equal("EVIDENCE_SUBMITTED",(await ExecutionView(c,started.WorkOrderId)).Current!.State);
    }

    [Fact]
    [Trait("Requirement","RAD-001-AC5")]
    public async Task Completion_replay_rechecks_human_actor_policy_opt_in_and_predecessor_and_the_list_is_vessel_scoped() {
        var clock=new DailyOfflineClock();var engineer=Guid.NewGuid();await using var host=WorkOrderOfflineHost(clock,engineer);using var c=Client(host);
        var policy=host.Services.GetRequiredService<WorkOrderOfflineSettings>().Policy!;policy.AllowCompletionRequest=true;
        var started=await InProgressWorkOrder(c,host.Services,engineer);
        var e=await EnrollWorkOrderOffline(c,started.WorkOrderId);
        await AssertCode(await DeliverWorkOrder(c,e,CompletionCaptured(e,Guid.NewGuid())),HttpStatusCode.Conflict,"offline_predecessor_pending");
        await AssertCode(await DeliverWorkOrder(c,e,CompletionCaptured(e) with{Evidence=new([new("X","1")],[],[])}),HttpStatusCode.BadRequest,"invalid_offline_command");
        await AssertCode(await DeliverWorkOrder(c,e,WorkOrderCaptured(e,new([new("X","1")],[],[])) with{PredecessorCommandId=Guid.NewGuid()}),HttpStatusCode.BadRequest,"invalid_offline_command");
        host.Services.GetRequiredService<FederationSettings>().Memberships[0].ActorKind="AI";
        await AssertCode(await DeliverWorkOrder(c,e,CompletionCaptured(e)),HttpStatusCode.Forbidden,"human_authority_required");
        host.Services.GetRequiredService<FederationSettings>().Memberships[0].ActorKind="Human";
        // Switching the opt-in off changes the policy fingerprint: the enrollment can no longer replay anything.
        // OFF-07 QA #4: the refusal comes from the fingerprint branch (Matches), not from the opt-in check, because an
        // evidence capture, which the opt-in never gates, is refused with the same code on this enrollment.
        policy.AllowCompletionRequest=false;
        await AssertCode(await DeliverWorkOrder(c,e,CompletionCaptured(e)),HttpStatusCode.Forbidden,"offline_policy_denied");
        await AssertCode(await DeliverWorkOrder(c,e,WorkOrderCaptured(e,new([new("X","1")],[],[]))),HttpStatusCode.Forbidden,"offline_policy_denied");
        policy.AllowCompletionRequest=true;
        // OFF-01: a capture time outside every issued lease window is refused.
        await AssertCode(await DeliverWorkOrder(c,e,CompletionCaptured(e) with{CapturedAt=e.ServerTime.AddDays(-2)}),HttpStatusCode.Conflict,"offline_capture_outside_lease");
        await using(var db=Db())Assert.False(await db.WorkOrderCompletionRequests.AnyAsync(r=>r.WorkOrderId==started.WorkOrderId,Ct));
        // Vessel scope: another vessel id is 404; a person without the work order read right is 403.
        await Token(c);
        await AssertCode(await c.GetAsync(CompletionRequestsPath(started.WorkOrderId,Guid.NewGuid()),Ct),HttpStatusCode.NotFound,"resource_unavailable");
        await AssertCode(await c.GetAsync(CompletionRequestsPath(Guid.NewGuid()),Ct),HttpStatusCode.NotFound,"resource_unavailable");
        var settings=host.Services.GetRequiredService<FederationSettings>();var m=settings.Memberships[0];
        settings.Memberships[0]=m with{Permissions=[..m.Permissions.Where(p=>p!="workorder.read")]};await Token(c);
        await AssertCode(await c.GetAsync(CompletionRequestsPath(started.WorkOrderId),Ct),HttpStatusCode.Forbidden,"permission_denied");
    }

    // OFF-07 QA #9: replay addressed to another tenant's vessel never reaches the enrollment (uniform gate denial, no
    // existence disclosure); an unknown enrollment is 404; the list of a foreign-tenant vessel is 404. Nothing is recorded.
    private async Task<HttpResponseMessage> DeliverWorkOrderAt(HttpClient c,WorkOrderOfflineContextDto e,WorkOrderOfflineCapture capture,Guid vessel,Guid? enrollment=null) {
        await Token(c);var body=JsonSerializer.Serialize(capture,new JsonSerializerOptions(JsonSerializerDefaults.Web));var digest=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
        using var message=new HttpRequestMessage(HttpMethod.Post,$"/api/v1/work-order-offline/{e.WorkOrderId:D}/{enrollment??e.Id:D}/replay?vesselId={vessel:D}"){Content=new StringContent(body,Encoding.UTF8,"application/json")};
        message.Headers.Add("Idempotency-Key",capture.CommandId.ToString("D"));message.Headers.Add("X-Offline-Hash",digest);
        message.Headers.Add("X-Offline-Signature",Convert.ToBase64String(offlineTestKeys[e.Id].SignData(Encoding.UTF8.GetBytes(digest),HashAlgorithmName.SHA256,DSASignatureFormat.IeeeP1363FixedFieldConcatenation)));
        return await c.SendAsync(message,Ct);
    }

    [Fact]
    [Trait("Requirement","RAD-001-AC5")]
    public async Task Completion_list_and_replay_never_cross_the_tenant_boundary() {
        var clock=new DailyOfflineClock();var engineer=Guid.NewGuid();await using var host=WorkOrderOfflineHost(clock,engineer);using var c=Client(host);
        host.Services.GetRequiredService<WorkOrderOfflineSettings>().Policy!.AllowCompletionRequest=true;
        var started=await InProgressWorkOrder(c,host.Services,engineer);var e=await EnrollWorkOrderOffline(c,started.WorkOrderId);
        var foreign=seed.Vessels.First(v=>v.TenantId!=SeedVessel.TenantId);
        await Token(c);
        await AssertCode(await c.GetAsync(CompletionRequestsPath(started.WorkOrderId,foreign.Id),Ct),HttpStatusCode.NotFound,"resource_unavailable");
        await AssertCode(await DeliverWorkOrderAt(c,e,CompletionCaptured(e),foreign.Id),HttpStatusCode.Forbidden,"permission_denied");
        await AssertCode(await DeliverWorkOrderAt(c,e,CompletionCaptured(e),SeedVessel.Id,Guid.NewGuid()),HttpStatusCode.NotFound,"resource_unavailable");
        await using var db=Db();
        Assert.False(await db.WorkOrderCompletionRequests.AnyAsync(r=>r.WorkOrderId==started.WorkOrderId,Ct));
        Assert.False(await db.WorkOrderOfflineOutcomes.AnyAsync(o=>o.WorkOrderId==started.WorkOrderId,Ct));
    }

    // OFF-07 QA #9 + #2: a completion chained on an evidence capture that is still an unresolved MaterialConflict is itself a
    // material conflict; after that capture is resolved by keepServer (its local evidence discarded) a new completion chained
    // on it is still a material conflict. No request is recorded either way.
    [Fact]
    [Trait("Requirement","RAD-001-AC5")]
    [Trait("Requirement","RAD-002-AC2")]
    public async Task Completion_chained_on_an_unresolved_or_server_retained_evidence_conflict_is_a_material_conflict() {
        var clock=new DailyOfflineClock();var engineer=Guid.NewGuid();await using var host=WorkOrderOfflineHost(clock,engineer);using var c=Client(host);
        host.Services.GetRequiredService<WorkOrderOfflineSettings>().Policy!.AllowCompletionRequest=true;
        var started=await InProgressWorkOrder(c,host.Services,engineer);var e=await EnrollWorkOrderOffline(c,started.WorkOrderId);
        await ExecutionOk(await Send(c,ExecutionPath(started.WorkOrderId,"/evidence"),new WorkOrderExecutionEvidenceCommand(started.WorkOrderId,started.Version,started.Revision,
            new([new("FICTIONAL-PRESSURE","7.1","bar")],[],[])),update:true));
        var evidence=WorkOrderCaptured(e,new([new("FICTIONAL-PRESSURE","6.9","bar")],[],[],"FICTIONAL offline"));
        using(var first=await DeliverWorkOrder(c,e,evidence))Assert.Equal("MaterialConflict",OfflineResult(await first.Content.ReadAsStringAsync(Ct)).Result);
        using(var open=await DeliverWorkOrder(c,e,CompletionCaptured(e,evidence.CommandId)))Assert.Equal("MaterialConflict",OfflineResult(await open.Content.ReadAsStringAsync(Ct)).Result);
        var detail=(await c.GetFromJsonAsync<WorkOrderOfflineConflictDto>("/api/v1/"+WorkOrderOfflinePath(started.WorkOrderId,e.Id,"conflicts/"+evidence.CommandId),Ct))!;
        var keep=WorkOrderCaptured(e,null) with{BaseVersion=detail.CurrentVersion,ParentCommandId=evidence.CommandId,ExpectedServerVersion=detail.CurrentVersion,Choice="keepServer",ReasonCode="CURRENT_SERVER_RETAINED"};
        using(var kept=await DeliverWorkOrder(c,e,keep))Assert.Equal("ServerRetained",OfflineResult(await kept.Content.ReadAsStringAsync(Ct)).Result);
        using(var later=await DeliverWorkOrder(c,e,CompletionCaptured(e,evidence.CommandId)))Assert.Equal("MaterialConflict",OfflineResult(await later.Content.ReadAsStringAsync(Ct)).Result);
        await using var db=Db();Assert.False(await db.WorkOrderCompletionRequests.AnyAsync(r=>r.WorkOrderId==started.WorkOrderId,Ct));
        Assert.Equal("IN_PROGRESS",(await ExecutionView(c,started.WorkOrderId)).Current!.State);
    }

    // OFF-07 QA #9 + #6: after a recorded request the work order is submitted and RETURNED to IN_PROGRESS online. A new
    // completion statement on the same enrollment is a material conflict (the execution moved on); the explicit human
    // useCaptured resolution records a second, separate request pending review. The execution state is never changed.
    [Fact]
    [Trait("Requirement","RAD-001-AC5")]
    public async Task After_a_return_to_in_progress_a_new_completion_resolved_with_use_captured_is_a_second_pending_request() {
        var clock=new DailyOfflineClock();var engineer=Guid.NewGuid();var verifier=Guid.NewGuid();await using var host=WorkOrderOfflineHost(clock,engineer);using var c=Client(host);
        host.Services.GetRequiredService<WorkOrderOfflineSettings>().Policy!.AllowCompletionRequest=true;
        var started=await InProgressWorkOrder(c,host.Services,engineer);var e=await EnrollWorkOrderOffline(c,started.WorkOrderId);
        var evidence=WorkOrderCaptured(e,new([new("FICTIONAL-VIB","4.2","mm/s")],[],[],"FICTIONAL offline work done"));
        using(var first=await DeliverWorkOrder(c,e,evidence))Assert.Equal("Committed",OfflineResult(await first.Content.ReadAsStringAsync(Ct)).Result);
        using(var requested=await DeliverWorkOrder(c,e,CompletionCaptured(e,evidence.CommandId)))Assert.Equal("CompletionRequested",OfflineResult(await requested.Content.ReadAsStringAsync(Ct)).Result);
        var current=(await ExecutionView(c,started.WorkOrderId)).Current!;
        var submitted=await ExecutionOk(await ExecutionTransition(c,current,"SUBMIT",current.EvidenceHash));
        ExecutionActor(host.Services,verifier,"Human","workorder.verify");await Token(c);
        var returned=await ExecutionOk(await ExecutionTransition(c,submitted,"RETURN",submitted.EvidenceHash,"EVIDENCE_INSUFFICIENT"));Assert.Equal("IN_PROGRESS",returned.State);
        ExecutionActor(host.Services,engineer,"Human","workorder.execute");await Token(c);
        var again=CompletionCaptured(e,evidence.CommandId);
        using(var conflicted=await DeliverWorkOrder(c,e,again))Assert.Equal("MaterialConflict",OfflineResult(await conflicted.Content.ReadAsStringAsync(Ct)).Result);
        var detail=(await c.GetFromJsonAsync<WorkOrderOfflineConflictDto>("/api/v1/"+WorkOrderOfflinePath(started.WorkOrderId,e.Id,"conflicts/"+again.CommandId),Ct))!;
        Assert.Equal("IN_PROGRESS",detail.CurrentState);Assert.Equal(new[]{"keepServer","useCaptured"},detail.Choices);
        var use=CompletionCaptured(e) with{BaseVersion=detail.CurrentVersion,ParentCommandId=again.CommandId,ExpectedServerVersion=detail.CurrentVersion,Choice="useCaptured",ReasonCode="INPUT_CORRECTED"};
        using(var resolved=await DeliverWorkOrder(c,e,use)) {
            var outcome=OfflineResult(await resolved.Content.ReadAsStringAsync(Ct));Assert.Equal("CompletionRequested",outcome.Result);Assert.Equal(again.CommandId,outcome.ParentCommandId);
        }
        Assert.Equal("IN_PROGRESS",(await ExecutionView(c,started.WorkOrderId)).Current!.State);
        await using var db=Db();
        var requests=await db.WorkOrderCompletionRequests.Where(r=>r.WorkOrderId==started.WorkOrderId).ToArrayAsync(Ct);
        Assert.Equal(2,requests.Length);Assert.All(requests,r=>Assert.Equal("PENDING_REVIEW",r.State));
        Assert.Equal(returned.Revision,Assert.Single(requests,r=>r.CommandId==use.CommandId).ExecutionRevision);
        var list=(await c.GetFromJsonAsync<WorkOrderCompletionRequestListDto>(CompletionRequestsPath(started.WorkOrderId),Ct))!;
        Assert.Equal(2,list.Items.Length);Assert.Single(list.Items,i=>!i.ExecutionChangedSince);Assert.False(list.HasMore);
    }
}
