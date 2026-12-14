using System.Text.Json;
using System.Text.Json.Serialization;

namespace Runekeep.Meta.Content;

/// <summary>Official art of one printing, from the Riot API.</summary>
public sealed record CardArt(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("image")] string Image,
    [property: JsonPropertyName("thumb")] string? Thumb,
    [property: JsonPropertyName("artist")] string? Artist);

/// <summary>
/// The file the app downloads (riot-cards.json): card art from riftbound-content-v1.
/// The API key never leaves the workflow; the app reads only this static file.
/// </summary>
public sealed record CardArtSnapshot(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("generatedAt")] DateTimeOffset GeneratedAt,
    [property: JsonPropertyName("contentVersion")] string? ContentVersion,
    [property: JsonPropertyName("cards")] IReadOnlyList<CardArt> Cards)
{
    public const int CurrentVersion = 1;
}

public static class CardArtSnapshotWriter
{
    public const string FileName = "riot-cards.json";

    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string Serialize(CardArtSnapshot snapshot) => JsonSerializer.Serialize(snapshot, Options);

    /// <summary>Writes riot-cards.json into <paramref name="directory"/> and returns its full path.</summary>
    public static async Task<string> WriteAsync(CardArtSnapshot snapshot, string directory, CancellationToken ct = default)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, FileName);
        await File.WriteAllTextAsync(path, Serialize(snapshot), ct).ConfigureAwait(false);
        return path;
    }
}
