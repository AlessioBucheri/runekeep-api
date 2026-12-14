using Runekeep.Meta.Content;

namespace Runekeep.Meta.Tests;

public class RiftboundContentTests
{
    private const string Json = """
        {"game":"riftbound","version":"1.2.0","lastUpdated":"2026-12-01",
         "sets":[
           {"id":"OGN","name":"Origins","cards":[
             {"id":"OGN-012","name":"Blazing Scorcher","set":"OGN","collectorNumber":12,
              "art":{"artist":"Someone","fullURL":"https://cdn.riot/full/ogn-012.png","thumbnailURL":"https://cdn.riot/thumb/ogn-012.png"},
              "stats":{"energy":5,"might":5}},
             {"id":"OGN-039a","name":"Alt art","collectorNumber":39,
              "art":{"fullURL":"https://cdn.riot/full/ogn-039a.png"},"stats":{}},
             {"id":"8f3c2a","name":"Odd id","set":"OGN","collectorNumber":7,
              "art":{"fullURL":"https://cdn.riot/full/odd.png"},"stats":{}},
             {"id":"OGN-013","name":"No art","collectorNumber":13,"art":{},"stats":{}},
             {"id":"OGN-014","name":"Plain http","collectorNumber":14,"art":{"fullURL":"http://cdn.riot/x.png"},"stats":{}},
             {"id":"OGN-012","name":"Duplicate","collectorNumber":12,"art":{"fullURL":"https://cdn.riot/dup.png"},"stats":{}}
           ]},
           {"id":"SFD","name":"Spiritforged"}
         ]}
        """;

    [Fact]
    public void Keeps_one_entry_per_printing_with_https_art()
    {
        var content = RiftboundContent.Parse(Json);
        var art = RiftboundContent.Art(content);

        Assert.Equal("1.2.0", content.Version);
        Assert.Equal(new[] { "OGN-012", "OGN-039a", "OGN-007" }, art.Select(a => a.Code));

        var scorcher = art[0];
        Assert.Equal("https://cdn.riot/full/ogn-012.png", scorcher.Image);
        Assert.Equal("https://cdn.riot/thumb/ogn-012.png", scorcher.Thumb);
        Assert.Equal("Someone", scorcher.Artist);
    }

    [Theory]
    [InlineData("OGN-012", null, null, 12, "OGN-012")]
    [InlineData("ogn-r03", null, null, 3, "ogn-r03")]
    [InlineData("OGN-299-STAR", null, null, 299, "OGN-299-STAR")]
    [InlineData("abc123", "sfd", null, 4, "SFD-004")]
    [InlineData("abc123", null, "UNL", 21, "UNL-021")]
    [InlineData("abc123", null, null, null, null)]
    public void Derives_the_printed_code(string id, string? cardSet, string? setId, int? number, string? expected) =>
        Assert.Equal(expected, RiftboundContent.CodeOf(new RiftboundCardDto(id, null, cardSet, number, null), setId));

    [Fact]
    public void Writes_the_snapshot_without_nulls()
    {
        var json = CardArtSnapshotWriter.Serialize(new CardArtSnapshot(
            1, "riot-api", DateTimeOffset.Parse("2026-12-14T03:41:00Z"), null,
            [new CardArt("OGN-012", "OGN-012", "Blazing Scorcher", "https://cdn.riot/a.png", null, null)]));

        Assert.Contains("\"code\":\"OGN-012\"", json);
        Assert.DoesNotContain("thumb", json);
        Assert.DoesNotContain("contentVersion", json);
    }

    [Fact]
    public void Reads_content_wrapped_in_data()
    {
        var wrapped = "{\"data\":" + Json + ",\"metadata\":{\"page\":1}}";

        var art = RiftboundContent.Art(RiftboundContent.Parse(wrapped));

        Assert.Equal(3, art.Count);
    }

    [Fact]
    public void Describes_the_shape_of_an_unexpected_response()
    {
        const string json = """{"data":{"game":"riftbound","items":[{"code":"OGN","cards":[{"slug":"x","img":{"src":"https://a"}}]}]},"metadata":{}}""";

        var text = RiftboundContent.Describe(json);

        Assert.Contains("$.data: Object", text);
        Assert.Contains("$.data.items: Array(1)", text);
        Assert.Contains("$.data.items[0].cards[0].img.src: String", text);
        Assert.Contains("sample: {\"slug\":\"x\",\"img\":{\"src\":\"https://a\"}}", text);
    }
}
