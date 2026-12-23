using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// PO UAT 05.12.2026 U-02/U-15: unit checks (no database). A DB rejection turned into 409/503 leaves one server log line
// with the correlation id and schema identifiers only; the conflict classification no longer treats every
// DbUpdateException as a stale version; audit rows carry stable entity codes and an actor kind instead of a raw id.
public sealed class DatabaseFailureObservationTests
{
    private sealed class Capture : ILogger
    {
        public List<(LogLevel Level, string Message)> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add((logLevel, formatter(state, exception)));
    }

    private static Npgsql.PostgresException Provider(string state, string? table = null, string? constraint = null, string detail = "Key (secret)=(value)") =>
        new("synthetic message with value 'Ada Lovelace'", "ERROR", "ERROR", state, detail: detail, schemaName: "audit", tableName: table, constraintName: constraint);

    [Fact]
    public void Value_too_long_is_logged_as_an_error_with_correlation_and_identifiers_but_no_values()
    {
        var http = new DefaultHttpContext { TraceIdentifier = "0123456789abcdef0123456789abcdef" };
        http.Request.Method = "POST";
        var log = new Capture();
        var failure = new DbUpdateException("wrapped", Provider("22001", "AuditEvents"));
        DatabaseFailureObservation.Record(log, http, failure);
        var (level, message) = Assert.Single(log.Lines);
        Assert.Equal(LogLevel.Error, level);
        Assert.Contains("22001", message); Assert.Contains("audit.AuditEvents", message); Assert.Contains(http.TraceIdentifier, message); Assert.Contains("POST", message);
        Assert.DoesNotContain("Ada", message); Assert.DoesNotContain("secret", message); Assert.DoesNotContain("value", message);
        // The endpoint catch recording the same failure again does not add a second line.
        DatabaseFailureObservation.Record(log, http, failure);
        Assert.Single(log.Lines);
    }

    [Fact]
    public void Serialization_and_unique_races_are_warnings()
    {
        var http = new DefaultHttpContext();
        var log = new Capture();
        DatabaseFailureObservation.Record(log, http, Provider("40001"));
        DatabaseFailureObservation.Record(log, http, new DbUpdateException("x", Provider("23505", "TugJobs", "PK_TugJobs")));
        Assert.All(log.Lines, l => Assert.Equal(LogLevel.Warning, l.Level));
        Assert.Contains("PK_TugJobs", log.Lines[1].Message);
    }

    [Fact]
    public void Unsafe_identifiers_are_withheld()
    {
        Assert.Equal("unavailable", DatabaseFailureObservation.Identifier("x'; DROP"));
        Assert.Equal("unavailable", DatabaseFailureObservation.Identifier(null));
        Assert.Equal("IX_AuditEvents_TenantId", DatabaseFailureObservation.Identifier("IX_AuditEvents_TenantId"));
    }

    [Fact]
    public void Only_concurrency_shaped_failures_are_write_conflicts()
    {
        Assert.False(PostgresFailure.IsWriteConflict(new DbUpdateException("x", Provider("22001"))));
        Assert.False(PostgresFailure.IsWriteConflict(new DbUpdateException("x", Provider("23503"))));
        Assert.True(PostgresFailure.IsWriteConflict(new DbUpdateException("x", Provider("23505"))));
        Assert.True(PostgresFailure.IsWriteConflict(new DbUpdateException("x", Provider("40001"))));
        Assert.True(PostgresFailure.IsWriteConflict(new DbUpdateConcurrencyException("xmin moved")));
    }

    [Fact]
    public void Audit_rows_describe_the_actor_by_kind_and_every_listed_type_has_a_stable_code()
    {
        var me = Guid.NewGuid(); var colleague = Guid.NewGuid(); var accounts = new HashSet<Guid> { me, colleague };
        AuditEvent Row(string actor, string type = "User") => new() { ActorId = actor, ActorType = type, Action = "Added", EntityType = "TugJob", EntityId = "1", CorrelationId = "c" };
        Assert.Equal("CurrentUser", AuditHistoryEndpoints.ActorDisplay(Row(me.ToString()), me, accounts));
        Assert.Equal("TenantUser", AuditHistoryEndpoints.ActorDisplay(Row(colleague.ToString()), me, accounts));
        Assert.Equal("UnknownUser", AuditHistoryEndpoints.ActorDisplay(Row(Guid.NewGuid().ToString()), me, accounts));
        Assert.Equal("UnknownUser", AuditHistoryEndpoints.ActorDisplay(Row("not-a-guid"), me, accounts));
        Assert.Equal("System", AuditHistoryEndpoints.ActorDisplay(Row("system:seed-import", "System"), me, accounts));
        // UAT2 T37: + defect lifecycle (4), safety review and decision (4), identity read (1), workflow approvals (4), connection decision (1).
        // UAT5 B-02: + permits/SIMOPS (6), risk (5), risk templates/method (5), safety event (2), MOC (6), work orders (4),
        // tug readiness (1), ideas (3), saved reports (3), tenant definitions (1), HR (15).
        Assert.Equal(82, AuditHistoryEndpoints.EntityCodes.Count);
        Assert.Equal(AuditHistoryEndpoints.Types.Order(), AuditHistoryEndpoints.EntityCodes.Keys.Order());
        Assert.Equal(AuditHistoryEndpoints.EntityCodes.Count, AuditHistoryEndpoints.EntityCodes.Values.Distinct().Count());
        Assert.Equal("defect_lifecycle_record", AuditHistoryEndpoints.EntityCodes["DefectLifecycleRecord"]);
        Assert.Equal("safety_identity_access", AuditHistoryEndpoints.EntityCodes["SafetyEventIdentityAccess"]);
        Assert.Equal("work_permit", AuditHistoryEndpoints.EntityCodes["WorkPermit"]);
        Assert.Equal("tug_readiness_decision", AuditHistoryEndpoints.EntityCodes["TugReadinessDecision"]);
        // The identity vault and reporter follow-up messages never enter the feed.
        foreach (var reporterRow in new[] { "SafetyEventIdentity", "SafetyEventMessage", "HrStateChange", "CommandReceipt" })
            Assert.False(AuditHistoryEndpoints.EntityCodes.ContainsKey(reporterRow), reporterRow);
        Assert.All(AuditHistoryEndpoints.EntityCodes.Values, code => Assert.Matches("^[a-z]+(_[a-z]+)*$", code));
        Assert.Equal("tug_job", AuditHistoryEndpoints.EntityCodes["TugJob"]);
    }

    [Fact]
    public void Safety_event_reporters_and_anonymous_idea_senders_are_withheld_unless_the_reader_is_that_person()
    {
        var me = Guid.NewGuid(); var reporter = Guid.NewGuid(); var anonymous = Guid.NewGuid(); var named = Guid.NewGuid();
        AuditEvent Row(string type, Guid actor, Guid? resource = null, string actorType = "User") =>
            new() { ActorId = actor.ToString(), ActorType = actorType, Action = "Added", EntityType = type, EntityId = "1", CorrelationId = "c", ResourceId = resource };
        var ideas = new HashSet<Guid> { anonymous };
        Assert.True(AuditHistoryEndpoints.WithholdActor(Row("SafetyEvent", reporter), me, ideas));
        Assert.True(AuditHistoryEndpoints.WithholdActor(Row("SafetyEventRevision", reporter), me, ideas));
        Assert.False(AuditHistoryEndpoints.WithholdActor(Row("SafetyEvent", me), me, ideas));
        Assert.True(AuditHistoryEndpoints.WithholdActor(Row("IdeaRecord", reporter, anonymous), me, ideas));
        Assert.True(AuditHistoryEndpoints.WithholdActor(Row("IdeaEvent", reporter, anonymous), me, ideas));
        Assert.False(AuditHistoryEndpoints.WithholdActor(Row("IdeaRecord", reporter, named), me, ideas));
        Assert.False(AuditHistoryEndpoints.WithholdActor(Row("IdeaEvaluation", reporter, anonymous), me, ideas));
        Assert.False(AuditHistoryEndpoints.WithholdActor(Row("SafetyEventTriage", reporter), me, ideas));
        Assert.False(AuditHistoryEndpoints.WithholdActor(Row("WorkPermit", reporter), me, ideas));
    }

    [Fact]
    public void Type_chain_names_the_exception_types_and_never_their_messages()
    {
        var error = new InvalidOperationException("secret value 12345", new TimeoutException("host=db password=x"));
        var chain = DatabaseFailureObservation.TypeChain(error);
        Assert.Equal("InvalidOperationException>TimeoutException", chain);
        Assert.DoesNotContain("secret", chain); Assert.DoesNotContain("password", chain);
        Exception deep = new Exception("x");
        for (var i = 0; i < 10; i++) deep = new Exception("x", deep);
        Assert.Equal(6, DatabaseFailureObservation.TypeChain(deep).Split('>').Length);
    }
}
