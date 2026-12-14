using Runekeep.Meta.Content;

namespace Runekeep.Meta.Tests;

public class RiftboundContentTests
{
    // Same shape as the real response: content wrapped in "data", images in "media".
    private const string Json = """
        {"data":{"game":"riftbound","version":"1.2.0","lastUpdated":"2026-12-01",
         "sets":[
           {"id":"OGN","name":"Origins","cards":[
             {"id":"a1","collectorNumber":12,"setId":"OGN","name":"Blazing Scorcher","publicCode":"OGN-012/298",
              "media":[{"type":"thumbnail","url":"https://cdn.riot/t/ogn-012.png","name":"t"},
                       {"type":"card","url":"https://cdn.riot/full/ogn-012.png","name":"f"}]},
             {"id":"a2","collectorNumber":39,"setId":"OGN","name":"Alt art","publicCode":"OGN-039a/298",
              "media":[{"type":"image","url":"https://cdn.riot/full/ogn-039a.png"}]},
             {"id":"a3","collectorNumber":7,"setId":"OGN","name":"No public code",
              "media":[{"type":"image","url":"https://cdn.riot/full/ogn-007.png"}]},
             {"id":"a4","collectorNumber":13,"setId":"OGN","name":"No media","publicCode":"OGN-013/298","media":[]},
             {"id":"a5","collectorNumber":14,"setId":"OGN","name":"Plain http","publicCode":"OGN-014/298",
              "media":[{"type":"image","url":"http://cdn.riot/x.png"}]},
             {"id":"a6","collectorNumber":12,"setId":"OGN","name":"Duplicate","publicCode":"OGN-012/298",
              "media":[{"type":"image","url":"https://cdn.riot/dup.png"}]}
           ]},
           {"id":"SFD","name":"Spiritforged"}
         ]},
         "metadata":{"version":"1","language":"en"}}
        """;

    [Fact]
    public void Keeps_one_entry_per_printing_with_https_art()
    {
        var content = RiftboundContent.Parse(Json);
        var art = RiftboundContent.Art(content);

        Assert.Equal("1.2.0", content.Version);
        Assert.Equal(new[] { "OGN-012", "OGN-039a", "OGN-007" }, art.Select(a => a.Code));

        var scorcher = art[0];
        Assert.Equal("a1", scorcher.Id);
        Assert.Equal("https://cdn.riot/full/ogn-012.png", scorcher.Image);
        Assert.Equal("https://cdn.riot/t/ogn-012.png", scorcher.Thumb);
    }

    [Fact]
    public void Reads_content_without_the_data_wrapper()
    {
        var bare = RiftboundContent.Parse("""{"version":"2","sets":[]}""");

        Assert.Equal("2", bare.Version);
    }

    [Theory]
    [InlineData("OGN-012/298", "x", null, 12, "OGN-012")]
    [InlineData("OGN-R03/012", "x", null, 3, "OGN-R03")]
    [InlineData("OGN-299-STAR/298", "x", null, 299, "OGN-299-STAR")]
    [InlineData(null, "ogn-040", null, 40, "ogn-040")]
    [InlineData(null, "abc123", "sfd", 4, "SFD-004")]
    [InlineData(null, "abc123", null, null, null)]
    public void Derives_the_printed_code(string? publicCode, string id, string? setId, int? number, string? expected) =>
        Assert.Equal(expected, RiftboundContent.CodeOf(new RiftboundCardDto(id, null, setId, number, publicCode, null), null));

    [Fact]
    public void Prefers_the_whole_card_over_other_images()
    {
        var card = new RiftboundCardDto("a", null, "OGN", 1, null,
        [
            new RiftboundMediaDto("artwork", "https://cdn.riot/crop.png", null),
            new RiftboundMediaDto("card-front", "https://cdn.riot/front.png", null),
            new RiftboundMediaDto("small", "https://cdn.riot/small.png", null),
        ]);

        Assert.Equal(("https://cdn.riot/front.png", "https://cdn.riot/small.png"), RiftboundContent.ImagesOf(card));
    }

    [Fact]
    public void Writes_the_snapshot_without_nulls()
    {
        var json = CardArtSnapshotWriter.Serialize(new CardArtSnapshot(
            1, "riot-api", DateTimeOffset.Parse("2026-12-14T03:41:00Z"), null,
            [new CardArt("OGN-012", "a1", "Blazing Scorcher", "https://cdn.riot/a.png", null, null)]));

        Assert.Contains("\"code\":\"OGN-012\"", json);
        Assert.DoesNotContain("thumb", json);
        Assert.DoesNotContain("contentVersion", json);
    }

    [Fact]
    public void Describes_the_shape_of_an_unexpected_response()
    {
        const string json = """{"data":{"game":"riftbound","items":[{"code":"OGN","cards":[{"slug":"x","tags":["a"],"img":{"src":"https://a"}}]}]},"metadata":{}}""";

        var text = RiftboundContent.Describe(json);

        Assert.Contains("$.data: Object", text);
        Assert.Contains("$.data.items: Array(1)", text);
        Assert.Contains("$.data.items[0].cards[0].img.src: String", text);
        Assert.Contains("sample: {\"slug\":\"x\",\"tags\":[\"a\"],\"img\":{\"src\":\"https://a\"}}", text);
    }
}
