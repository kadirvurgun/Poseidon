using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Poseidon.Persistence;

namespace Poseidon.Api;

// U-02 (PO UAT 05.12.2026): a database rejection that an endpoint turns into 409/503 must leave a server-side trace that
// support can join with the correlation id the user sees. Schema identifiers and the SQL state only: never provider
// messages or details (a unique-key detail repeats the values), SQL text, parameters, identity or request URL.
internal static class DatabaseFailureObservation
{
    internal const string Category = "Poseidon.DatabaseBoundary";
    private const string LoggedItem = "Poseidon.DatabaseFailureLogged";

    internal sealed record Shape(string SqlState, string Schema, string Table, string Column, string Constraint, bool Expected);

    // Serialization, deadlock and racing unique keys are normal optimistic-concurrency outcomes (Warning). Everything else
    // (22001 value too long, 23502/23503/23514 constraint rejections, connection loss) is a defect or outage (Error).
    internal static Shape Describe(Exception error)
    {
        var provider = PostgresFailure.Provider(error);
        var state = provider?.SqlState is { Length: 5 } s && s.All(char.IsAsciiLetterOrDigit) ? s : "unavailable";
        return new(state, Identifier(provider?.SchemaName), Identifier(provider?.TableName), Identifier(provider?.ColumnName),
            Identifier(provider?.ConstraintName), PostgresFailure.IsConflict(error));
    }

    // Exception type names only (outermost first, at most 6): never messages, which can repeat values or connection details.
    internal static string TypeChain(Exception error)
    {
        var names = new List<string>();
        for (Exception? e = error; e != null && names.Count < 6; e = e.InnerException) names.Add(e.GetType().Name);
        return string.Join(">", names);
    }

    internal static string Identifier(string? value) =>
        value is { Length: > 0 and <= 128 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? value : "unavailable";

    internal static string Endpoint(HttpContext http)
    {
        var name = http.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IEndpointNameMetadata>()?.EndpointName;
        return Identifier(name?.Replace('-', '_').Replace('.', '_'));
    }

    internal static void Record(HttpContext http, Exception error) =>
        Record(http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(Category), http, error);

    internal static void Record(ILogger logger, HttpContext http, Exception error)
    {
        // The interceptor sees the provider exception first; an endpoint catch that records the wrapping exception again
        // must not log a second line for the same failure.
        var root = PostgresFailure.Provider(error) ?? (Exception?)(error as DbException) ?? error;
        if (ReferenceEquals(http.Items[LoggedItem], root)) return;
        http.Items[LoggedItem] = root;
        var shape = Describe(error);
        logger.Log(shape.Expected ? LogLevel.Warning : LogLevel.Error,
            "Database command rejected. SQL state {SqlState}; table {Schema}.{Table}; column {Column}; constraint {Constraint}; endpoint {Endpoint} {Method}; correlation {CorrelationId}",
            shape.SqlState, shape.Schema, shape.Table, shape.Column, shape.Constraint, Endpoint(http), http.Request.Method, http.TraceIdentifier);
    }
}

// One registration on the request-scoped business context covers every endpoint, including the ones whose catch blocks
// translate the failure into command_outcome_withheld / service_unavailable without logging.
internal sealed class DatabaseFailureInterceptor(HttpContext http, ILogger logger) : DbCommandInterceptor
{
    public override void CommandFailed(DbCommand command, CommandErrorEventData eventData)
    {
        DatabaseFailureObservation.Record(logger, http, eventData.Exception);
        base.CommandFailed(command, eventData);
    }

    public override Task CommandFailedAsync(DbCommand command, CommandErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        DatabaseFailureObservation.Record(logger, http, eventData.Exception);
        return base.CommandFailedAsync(command, eventData, cancellationToken);
    }
}
