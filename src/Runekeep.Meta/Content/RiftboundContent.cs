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

/// <summary>One printing. <see cref="PublicCode"/> is the code printed on the card, e.g. "OGN-001/298".</summary>
public sealed record RiftboundCardDto(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("setId")] string? SetId,
    [property: JsonPropertyName("collectorNumber")] int? CollectorNumber,
    [property: JsonPropertyName("publicCode")] string? PublicCode,
    [property: JsonPropertyName("media")] IReadOnlyList<RiftboundMediaDto>? Media);

/// <summary>An image of the card; <see cref="Type"/> tells which (full card, thumbnail…).</summary>
public sealed record RiftboundMediaDto(
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("url")] string? Url,
    [property: JsonPropertyName("name")] string? Name);

/// <summary>Turns the API response into the art list the app reads, keyed by printed code ("OGN-012").</summary>
public static partial class RiftboundContent
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Reads the response; the content may come wrapped as { "data": { … }, "metadata": { … } }.</summary>
    public static RiftboundContentDto Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var content = root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("data", out var data)
            && data.ValueKind == JsonValueKind.Object
                ? data
                : root;
        return content.Deserialize<RiftboundContentDto>(Options)
            ?? throw new FormatException("Empty Riftbound content response.");
    }

    /// <summary>
    /// Shape of a response, for the job's log when no art is found: every field down to a few levels
    /// (arrays through their first item), then the first item of the deepest array in full
    /// (public card data; the API key is never in it).
    /// </summary>
    public static string Describe(string json, int maxDepth = 8, int maxSampleLength = 2000)
    {
        using var doc = JsonDocument.Parse(json);
        var lines = new List<string>();
        JsonElement? sample = null;
        var sampleDepth = -1;

        void Walk(JsonElement e, string path, int depth)
        {
            if (lines.Count >= 120) return;
            switch (e.ValueKind)
            {
                case JsonValueKind.Object:
                    foreach (var p in e.EnumerateObject())
                    {
                        var child = $"{path}.{p.Name}";
                        lines.Add($"{child}: {Kind(p.Value)}");
                        if (depth < maxDepth) Walk(p.Value, child, depth + 1);
                    }
                    break;
                case JsonValueKind.Array when e.GetArrayLength() > 0:
                    if (depth > sampleDepth && e[0].ValueKind == JsonValueKind.Object) (sample, sampleDepth) = (e[0], depth);
                    if (depth < maxDepth) Walk(e[0], $"{path}[0]", depth + 1);
                    break;
            }
        }

        Walk(doc.RootElement, "$", 0);
        if (sample is { } item)
        {
            var raw = item.GetRawText();
            lines.Add($"sample: {(raw.Length > maxSampleLength ? raw[..maxSampleLength] + "…" : raw)}");
        }
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>"String", "Object" or "Array(12)".</summary>
    private static string Kind(JsonElement e) =>
        e.ValueKind == JsonValueKind.Array ? $"Array({e.GetArrayLength()})" : e.ValueKind.ToString();

    /// <summary>One entry per card that has art; the first one wins when two share a code.</summary>
    public static IReadOnlyList<CardArt> Art(RiftboundContentDto content) =>
        (content.Sets ?? Enumerable.Empty<RiftboundSetDto>())
            .SelectMany(set => (set.Cards ?? Enumerable.Empty<RiftboundCardDto>()).Select(card => (set, card)))
            .Select(x => ToArt(x.set, x.card))
            .OfType<CardArt>()
            .DistinctBy(a => a.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// The printed code of a card, as the app writes it ("OGN-012", "OGN-039a", "OGN-R03"): the public
    /// code without the set size ("OGN-012/298" → "OGN-012"), else the id when it has that form, else the
    /// set and the collector number padded to three digits. The app compares codes ignoring case.
    /// </summary>
    public static string? CodeOf(RiftboundCardDto card, string? setId)
    {
        foreach (var candidate in new[] { card.PublicCode?.Split('/')[0], card.Id })
        {
            var code = candidate?.Trim();
            if (code is not null && PrintedCode().IsMatch(code)) return code;
        }
        var set = (card.SetId ?? setId)?.Trim();
        return string.IsNullOrEmpty(set) || card.CollectorNumber is not > 0
            ? null
            : $"{set.ToUpperInvariant()}-{card.CollectorNumber:D3}";
    }

    /// <summary>
    /// The full card image and, when there is one, a smaller one: a medium whose type names the whole
    /// card ("card", "front", "full") wins, then any medium that is not a thumbnail.
    /// </summary>
    public static (string? Image, string? Thumb) ImagesOf(RiftboundCardDto card)
    {
        var media = (card.Media ?? Enumerable.Empty<RiftboundMediaDto>())
            .Select(m => (Type: m.Type?.ToLowerInvariant() ?? string.Empty, Url: HttpsOrNull(m.Url)))
            .Where(m => m.Url is not null)
            .ToList();
        bool IsThumb(string type) => type.Contains("thumb") || type.Contains("small");
        var image = media.FirstOrDefault(m => !IsThumb(m.Type) && WholeCard().IsMatch(m.Type)).Url
            ?? media.FirstOrDefault(m => !IsThumb(m.Type)).Url
            ?? media.FirstOrDefault().Url;
        var thumb = media.FirstOrDefault(m => IsThumb(m.Type)).Url;
        return (image, thumb);
    }

    private static CardArt? ToArt(RiftboundSetDto set, RiftboundCardDto card)
    {
        var (image, thumb) = ImagesOf(card);
        var code = CodeOf(card, set.Id);
        return image is null || code is null ? null : new CardArt(code, card.Id ?? code, card.Name, image, thumb, null);
    }

    private static string? HttpsOrNull(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps ? u.ToString() : null;

    [GeneratedRegex(@"^[A-Za-z]{2,4}-[A-Za-z]?\d{1,3}[A-Za-z]?(?:-[A-Za-z]+)?$")]
    private static partial Regex PrintedCode();

    [GeneratedRegex("card|front|full")]
    private static partial Regex WholeCard();
}
