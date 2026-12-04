using System.Text.Json;
using Poseidon.Api;
using Xunit;

namespace Poseidon.Api.Tests;

// Every accepted HR request gets a fingerprint before it runs; a request of the full accepted depth must not fail there.
public sealed class HrFingerprintTests
{
    private sealed record Item(string? Title);
    private sealed record Part(Item[] Items);
    private sealed record Command(Part Checklist);

    [Fact]
    public void A_command_of_the_deepest_accepted_body_has_a_stable_fingerprint_that_depends_on_its_innermost_value()
    {
        var first = HrEndpoints.Fingerprint("Create", null, null, new Command(new([new("FICTIONAL a")])));
        Assert.Equal(first, HrEndpoints.Fingerprint("Create", null, null, new Command(new([new("FICTIONAL a")]))));
        Assert.NotEqual(first, HrEndpoints.Fingerprint("Create", null, null, new Command(new([new("FICTIONAL b")]))));
        // The same body is at the limit of the request parser: one level more is refused before a fingerprint is needed.
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        using (JsonDocument.Parse(JsonSerializer.Serialize(new Command(new([new("FICTIONAL a")])), web), new JsonDocumentOptions { MaxDepth = 4 })) { }
        Assert.ThrowsAny<JsonException>(() => JsonDocument.Parse("""{"a":{"b":[{"c":{}}]}}""", new JsonDocumentOptions { MaxDepth = 4 }));
    }
}
