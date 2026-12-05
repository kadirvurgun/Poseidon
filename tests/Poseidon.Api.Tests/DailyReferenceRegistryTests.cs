using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// DEV-097 / T-OPS2-001, DEV-098 / T-OPS2-002: owning lookup registry. Pure, no
// host or database: only paths that never reach a reader's database query.
[Trait("Requirement", "DEV-097")]
[Trait("Requirement", "DEV-098")]
public sealed class DailyReferenceRegistryTests
{
    private static DailyReferenceRegistry Registry(params IDailyReferenceReader[] extra) =>
        new([new DailyCrewAssignmentReferenceReader(new CrewAssignmentPolicy(), new CrewPositionPolicy(), new FederationSettings()),new DailyPortCallReferenceReader(), new DailyEvidenceReferenceReader(), .. extra]);
    private static TrustedActor Actor(params string[] permissions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), ["directory.read", .. permissions], true, false, []) { RoleContext = Guid.NewGuid().ToString("D") };
    private static DailyReferenceContext Context(string kind, TrustedActor actor) => new(null!, actor, Guid.NewGuid(), kind, DateTimeOffset.UnixEpoch);

    private sealed class FakeEngineReader(string field) : IDailyReferenceReader
    {
        public string Source => "work-order";
        public bool Supports(string kind, string key) => kind == "Engine" && key == field;
        public bool Available(TrustedActor actor) => true;
        public Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) => Task.FromResult(new DailyReferenceCheck("Current", pin.Revision, "TEST"));
        public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string key, int take, CancellationToken ct) => Task.FromResult(Array.Empty<DailyReferenceOptionDto>());
    }

    // Deck officer_of_watch reader stand-in: effective only on 2026-11-19; resolution depends on log_date.
    private sealed class FakeWatchReader : IDailyReferenceReader
    {
        public int Calls { get; private set; }
        public string Source => "crew-assignment";
        public bool Supports(string kind, string key) => kind == "Deck" && key == "officer_of_watch";
        public bool Available(TrustedActor actor) => true;
        public IReadOnlyCollection<string> DependsOn => ["log_date"];
        public Task<DailyReferenceCheck> Resolve(DailyReferenceContext c, DailyReferencePin pin, CancellationToken ct) {
            Calls++;
            return Task.FromResult(c.Fields?.GetValueOrDefault("log_date")?.Value == "2026-11-19"
                ? new DailyReferenceCheck("Current", pin.Revision, "TEST") : new DailyReferenceCheck("ReviewRequired", pin.Revision, "ASSIGNMENT_NOT_EFFECTIVE_ON_LOG_DATE"));
        }
        public Task<DailyReferenceOptionDto[]> Options(DailyReferenceContext c, string key, int take, CancellationToken ct) => Task.FromResult(Array.Empty<DailyReferenceOptionDto>());
    }

    [Fact]
    public async Task Changing_log_date_reverifies_an_unchanged_officer_of_watch_pin() {
        var reader = new FakeWatchReader(); var registry = new DailyReferenceRegistry([reader]); var ct = TestContext.Current.CancellationToken;
        Assert.Contains("log_date", new DailyCrewAssignmentReferenceReader(new CrewAssignmentPolicy(), new CrewPositionPolicy(), new FederationSettings()).DependsOn);
        var pin = new DailyReferencePin("crew-assignment", Guid.NewGuid(), 1).Token;
        Dictionary<string, DailyValue> Fields(string date) => new() { ["officer_of_watch"] = new("Known", pin), ["log_date"] = new("Known", date) };
        DailyReferenceContext Ctx(Dictionary<string, DailyValue> fields) => new(null!, Actor("crew.read"), Guid.NewGuid(), "Deck", DateTimeOffset.UnixEpoch, fields);
        var saved = Fields("2026-11-19");
        // Unrelated edit: the pin and its dependency are unchanged, so it is not re-resolved.
        Assert.Null(await registry.RefusedLink(Ctx(saved), saved, saved, ct)); Assert.Equal(0, reader.Calls);
        // A new log_date on which the assignment is not effective rejects the unchanged pin.
        var moved = Fields("2026-11-20");
        Assert.Equal("officer_of_watch", await registry.RefusedLink(Ctx(moved), moved, saved, ct)); Assert.Equal(1, reader.Calls);
        // A log_date change where the pin remains effective is accepted after re-verification.
        Assert.Null(await registry.RefusedLink(Ctx(saved), saved, moved, ct)); Assert.Equal(2, reader.Calls);
    }

    [Fact]
    public void Owning_readers_resolve_only_their_source_fields() {
        var registry = Registry();
        Assert.True(registry.Resolvable("Deck", "officer_of_watch"));
        Assert.True(registry.Resolvable("Noon", "from_port")); Assert.True(registry.Resolvable("Noon", "to_port"));
        Assert.True(registry.Resolvable("Noon", "evidence_ref")); Assert.True(registry.Resolvable("Deck", "evidence_ref"));
        Assert.True(registry.Resolvable("Engine", "watch_engineer")); Assert.True(registry.Resolvable("Engine", "evidence_ref"));
        // Without its own reader a field stays unavailable.
        Assert.False(registry.Resolvable("Noon", "voyage_id")); Assert.False(registry.Resolvable("Engine", "work_orders"));
        // Server-owned and non-reference keys can never become resolvable.
        Assert.False(registry.Resolvable("Noon", "vessel_id")); Assert.False(registry.Resolvable("Noon", "activity"));
        var noon = registry.Schema("Noon");
        Assert.True(noon.Single(f => f.Key == "voyage_id").ReferenceUnavailable);
        Assert.False(noon.Single(f => f.Key == "from_port").ReferenceUnavailable);
        Assert.True(noon.Single(f => f.Key == "vessel_id").ReadOnly);
        // Capability projection never changes the source schema hash input.
        Assert.Equal(DailyOperationsPolicy.Schema("Noon").Select(f => f.Key), noon.Select(f => f.Key));
    }

    [Fact]
    public void Every_reference_field_of_every_record_family_has_exactly_one_reader() {
        var services = new ServiceCollection(); services.AddSingleton(new CrewAssignmentPolicy()); services.AddSingleton(new CrewPositionPolicy()); services.AddSingleton(new FederationSettings()); services.AddDailyReferenceReaders();
        using var provider = services.BuildServiceProvider(); using var scope = provider.CreateScope(); var registry = scope.ServiceProvider.GetRequiredService<DailyReferenceRegistry>();
        foreach (var kind in RecordReferences.Kinds) foreach (var field in RecordReferences.Fields(kind)) Assert.True(registry.Resolvable(kind, field), kind + "." + field);
    }

    [Fact]
    public void Another_package_plugs_an_engine_reader_without_editing_the_policy_and_ambiguity_fails_closed() {
        var plugged = Registry(new FakeEngineReader("work_orders"));
        Assert.True(plugged.Resolvable("Engine", "work_orders"));
        Assert.False(plugged.Schema("Engine").Single(f => f.Key == "work_orders").ReferenceUnavailable);
        var ambiguous = Registry(new FakeEngineReader("work_orders"), new FakeEngineReader("work_orders"));
        Assert.False(ambiguous.Resolvable("Engine", "work_orders"));
        Assert.Null(ambiguous.For("Engine", "work_orders"));
    }

    [Fact]
    public async Task Unknown_missing_unregistered_invalid_and_unreadable_references_never_become_current() {
        var registry = Registry(); var ct = TestContext.Current.CancellationToken;
        var pin = new DailyReferencePin("crew-assignment", Guid.NewGuid(), 2).Token;
        var noCrew = Context("Deck", Actor("daily.deck.read"));
        Assert.Equal("Unknown", (await registry.Describe(noCrew, "officer_of_watch", new("Unknown", null), ct)).State);
        Assert.Equal("Missing", (await registry.Describe(noCrew, "officer_of_watch", null, ct)).State);
        Assert.Equal("SourceUnavailable", (await registry.Describe(Context("Noon", Actor()), "voyage_id", new("Known", "voyage:" + Guid.NewGuid() + "@1"), ct)).State);
        Assert.Equal("Invalid", (await registry.Describe(noCrew, "officer_of_watch", new("Known", "evidence:" + Guid.NewGuid() + "@1"), ct)).State);
        var hidden = await registry.Describe(noCrew, "officer_of_watch", new("Known", pin), ct);
        Assert.Equal("NotVisible", hidden.State); Assert.Null(hidden.Id);
        // An unchanged earlier pin is not re-resolved on a later unrelated edit.
        var fields = new Dictionary<string, DailyValue> { ["officer_of_watch"] = new("Known", pin) };
        Assert.Null(await registry.RefusedLink(noCrew, fields, fields, ct));
        // A changed pin that the actor cannot resolve is rejected (never Known by fallback).
        Assert.Equal("officer_of_watch", await registry.RefusedLink(noCrew, fields, new Dictionary<string, DailyValue>(), ct));
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task A_picker_reads_one_page_and_reads_on_only_for_skipped_rows_or_a_search()
    {
        var rows = Enumerable.Range(0, 1000).ToArray(); var pages = new List<(int, int)>();
        Task<int[]> Page(int skip, int size) { pages.Add((skip, size)); return Task.FromResult(rows.Skip(skip).Take(size).ToArray()); }
        static Task<DailyReferenceOptionDto?> Option(int n) => Task.FromResult<DailyReferenceOptionDto?>(new("t" + n, "test", Guid.NewGuid(), 1, "row " + n, "TEST"));
        Assert.Equal(51, (await ReferenceText.Pick(Page, Option, null, 51)).Length); Assert.Equal([(0, 51)], pages);
        // The first 60 rows cannot be chosen or read: the list is still full.
        pages.Clear(); var later = await ReferenceText.Pick(Page, n => n < 30 ? Task.FromResult<DailyReferenceOptionDto?>(null) : n < 60 ? throw new InvalidDataException() : Option(n), null, 51);
        Assert.Equal((51, "row 60"), (later.Length, later[0].Label)); Assert.Equal([(0, 51), (51, 200)], pages);
        pages.Clear(); Assert.Equal("row 950", Assert.Single(await ReferenceText.Pick(Page, Option, "ROW 950", 51)).Label); Assert.All(pages, p => Assert.Equal(200, p.Item2)); Assert.Equal(1000, pages[^1].Item1);
        // A record that moved to the next page is listed once.
        rows = [.. Enumerable.Range(0, 200), 199, 200]; Assert.Equal(2, (await ReferenceText.Pick(Page, n => n < 199 ? Task.FromResult<DailyReferenceOptionDto?>(null) : Option(n), null, 51)).Length);
    }
}
