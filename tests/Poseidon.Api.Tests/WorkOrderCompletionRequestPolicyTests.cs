using System.Text.Json;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// OFF-07 (RAD-001-AC5): the offline completion statement is an explicit opt-in of the work order offline policy. Off by
// default; while off the policy fingerprint is exactly what it was before OFF-07 (no forced re-enrollment); switching it
// on changes the fingerprint, so enrollments made without it can never replay a completion statement.
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-001-AC5")]
public sealed class WorkOrderCompletionRequestPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 8, 0, 0, TimeSpan.Zero);
    private static WorkOrderOfflinePolicy Policy(Guid tenant, Guid actor, Guid vessel) => new() {
        Version = "fictional-wo-v1", SourceVersion = WorkOrderExecutionPolicy.SourceVersion, StoragePolicyReference = "FICTIONAL storage",
        KeyPolicyReference = "FICTIONAL key", RetentionPolicyReference = "FICTIONAL retention", RetentionSeconds = 7200, LeaseSeconds = 600,
        NotBefore = Now.AddDays(-1), ExpiresAt = Now.AddDays(1), MaxEnrollments = 2, MaxRecords = 8, MaxEncryptedBytes = 262144, MaxDeviceRecords = 16, MaxDeviceEncryptedBytes = 1048576,
        Fields = WorkOrderOfflinePolicy.EvidenceParts.Select(p => new WorkOrderOfflineField(p, "FICTIONAL", "FICTIONAL", "RestrictedOperationalDraft")).ToArray(),
        Scopes = [new(tenant, actor, vessel)] };

    [Fact]
    public void Completion_statement_is_off_by_default_and_absent_from_the_fingerprint_while_off()
    {
        Guid tenant = Guid.NewGuid(), actor = Guid.NewGuid(), vessel = Guid.NewGuid();
        var policy = Policy(tenant, actor, vessel);
        Assert.False(policy.AllowCompletionRequest);
        Assert.DoesNotContain("AllowCompletionRequest", JsonSerializer.Serialize(policy), StringComparison.Ordinal);
        var off = policy.Snapshot().Fingerprint();
        policy.AllowCompletionRequest = true;
        Assert.Contains("\"AllowCompletionRequest\":true", JsonSerializer.Serialize(policy), StringComparison.Ordinal);
        var settings = new WorkOrderOfflineSettings { Policy = policy };
        var snapshot = settings.For(tenant, actor, vessel, Now)!;
        Assert.True(snapshot.AllowCompletionRequest);
        Assert.NotEqual(off, snapshot.Fingerprint());
        // The opt-in never widens scope or relaxes classification.
        Assert.Null(settings.For(tenant, Guid.NewGuid(), vessel, Now));
        policy.Fields = [.. policy.Fields.Take(4)];
        Assert.False(policy.Configured);
    }

    [Fact]
    public void The_offline_operations_are_the_evidence_capture_and_the_completion_request_only()
    {
        Assert.Equal(WorkOrderOfflinePolicy.Operation, WorkOrderCompletionRequestRules.EvidenceOperation);
        Assert.Equal(["work-order.execution-evidence.v1", "work-order.completion-request.v1"], WorkOrderCompletionRequestRules.Operations);
    }
}
