using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Runekeep.Meta.Content;

/// <summary>
/// Response of Riot's riftbound-content-v1 endpoint (GET /riftbound/content/v1/contents):
/// every set with its cards. Only the fields the app needs are read.
/// </summary>
public sealed record RiftboundContentDto(
    [property: JsonPropertyName("game")] string? Game,
    [property: JsonPropertyName("version")] string? Version,
    [property: JsonPropertyName("lastUpdated")] string? LastUpdated,
    [property: JsonPropertyName("sets")] IReadOnlyList<RiftboundSetDto>? Sets);

public sealed record RiftboundSetDto(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("cards")] IReadOnlyList<RiftboundCardDto>? Cards);

public sealed record RiftboundCardDto(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("set")] string? Set,
    [property: JsonPropertyName("collectorNumber")] int? CollectorNumber,
    [property: JsonPropertyName("art")] RiftboundArtDto? Art);

public sealed record RiftboundArtDto(
    [property: JsonPropertyName("artist")] string? Artist,
    [property: JsonPropertyName("fullURL")] string? FullUrl,
    [property: JsonPropertyName("thumbnailURL")] string? ThumbnailUrl);

/// <summary>Turns the API response into the art list the app reads, keyed by printed code ("OGN-012").</summary>
public static partial class RiftboundContent
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static RiftboundContentDto Parse(string json) =>
        JsonSerializer.Deserialize<RiftboundContentDto>(json, Options)
        ?? throw new FormatException("Empty Riftbound content response.");

    /// <summary>
    /// Shape of a response, for the job's log when no art is found: top-level fields, the fields of
    /// the first set and the first card in full (public card data; the API key is never in it).
    /// </summary>
    public static string Describe(string json, int maxCardLength = 2000)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var lines = new List<string> { $"root: {Shape(root)}" };
        if (FirstArrayItem(root) is { } set)
        {
            lines.Add($"first item: {Shape(set)}");
            if (FirstArrayItem(set) is { } card)
            {
                var raw = card.GetRawText();
                lines.Add($"first nested item: {(raw.Length > maxCardLength ? raw[..maxCardLength] + "…" : raw)}");
            }
        }
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>"{game: String, sets: Array(12)}" or "Array(12)".</summary>
    private static string Shape(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => "{" + string.Join(", ", e.EnumerateObject().Select(p => $"{p.Name}: {Kind(p.Value)}")) + "}",
        _ => Kind(e),
    };

    private static string Kind(JsonElement e) =>
        e.ValueKind == JsonValueKind.Array ? $"Array({e.GetArrayLength()})" : e.ValueKind.ToString();

    /// <summary>The first element of the first non-empty array: the element itself, or inside an object.</summary>
    private static JsonElement? FirstArrayItem(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Array) return e.GetArrayLength() > 0 ? e[0] : null;
        if (e.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in e.EnumerateObject())
            if (p.Value.ValueKind == JsonValueKind.Array && p.Value.GetArrayLength() > 0) return p.Value[0];
        return null;
    }

    /// <summary>One entry per card that has art; the first one wins when two share a code.</summary>
    public static IReadOnlyList<CardArt> Art(RiftboundContentDto content) =>
        (content.Sets ?? Enumerable.Empty<RiftboundSetDto>())
            .SelectMany(set => (set.Cards ?? Enumerable.Empty<RiftboundCardDto>()).Select(card => (set, card)))
            .Select(x => ToArt(x.set, x.card))
            .OfType<CardArt>()
            .DistinctBy(a => a.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// The printed code of a card: its id when Riot already uses that form ("OGN-012", "OGN-039a",
    /// "OGN-R03"), otherwise the set and the collector number padded to three digits.
    /// The app compares codes ignoring case.
    /// </summary>
    public static string? CodeOf(RiftboundCardDto card, string? setId)
    {
        var id = card.Id?.Trim();
        if (id is not null && PrintedCode().IsMatch(id)) return id;
        var set = (card.Set ?? setId)?.Trim();
        return string.IsNullOrEmpty(set) || card.CollectorNumber is not > 0
            ? null
            : $"{set.ToUpperInvariant()}-{card.CollectorNumber:D3}";
    }

    private static CardArt? ToArt(RiftboundSetDto set, RiftboundCardDto card)
    {
        var image = HttpsOrNull(card.Art?.FullUrl);
        var code = CodeOf(card, set.Id);
        return image is null || code is null
            ? null
            : new CardArt(code, card.Id ?? code, card.Name, image, HttpsOrNull(card.Art?.ThumbnailUrl), card.Art?.Artist);
    }

    private static string? HttpsOrNull(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? u.ToString() : null;

    [GeneratedRegex(@"^[A-Za-z]{2,4}-[A-Za-z]?\d{1,3}[A-Za-z]?(?:-[A-Za-z]+)?$")]
    private static partial Regex PrintedCode();
}
