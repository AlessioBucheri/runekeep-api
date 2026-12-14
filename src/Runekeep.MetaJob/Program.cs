using Runekeep.Meta.Content;
using Runekeep.Meta.News;
using Runekeep.Meta.Riot;
using Runekeep.Meta.Snapshot;

// Usage: dotnet run --project src/Runekeep.MetaJob -- [output directory, default "site"]
var outputDirectory = args.Length > 0 ? args[0] : "site";

using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(1) };
http.DefaultRequestHeaders.UserAgent.ParseAdd("Runekeep-MetaJob/1.0 (+https://github.com/AlessioBucheri/runekeep-api)");
var client = new RiotNewsClient(http);

// Card art from the Riot API, on its own like the news: without a key (local runs, forks) it is skipped.
var apiKey = Environment.GetEnvironmentVariable("RIOT_API_KEY");
if (string.IsNullOrWhiteSpace(apiKey))
{
    Console.WriteLine("RIOT_API_KEY not set: riot-cards.json skipped.");
}
else
{
    try
    {
        var region = Environment.GetEnvironmentVariable("RIOT_API_REGION") is { Length: > 0 } r ? r : "americas";
        var json = await new RiotApiClient(http, apiKey.Trim(), region).GetRiftboundContentJsonAsync();
        var content = RiftboundContent.Parse(json);
        var art = RiftboundContent.Art(content);
        if (art.Count == 0)
        {
            // Shows how the response is built, to adapt the reader if Riot names the fields differently.
            Console.Error.WriteLine(RiftboundContent.Describe(json));
            throw new FormatException("No card art in the Riot API response: refusing to publish an empty file.");
        }
        var path = await CardArtSnapshotWriter.WriteAsync(
            new CardArtSnapshot(CardArtSnapshot.CurrentVersion, "riot-api", DateTimeOffset.UtcNow, content.Version, art),
            outputDirectory);
        Console.WriteLine($"Wrote art of {art.Count} printings from {content.Sets?.Count ?? 0} sets to {path}");
        // A few codes in the log, to check they match the app's ("OGN-012", "OGN-039a"…), and which images were taken.
        Console.WriteLine($"  e.g. {string.Join(", ", art.Take(5).Select(a => $"{a.Code} (id {a.Id})"))}");
        Console.WriteLine($"  image {art[0].Image}, thumb {art[0].Thumb ?? "-"}");
        if (content.Sets?.FirstOrDefault()?.Cards?.FirstOrDefault() is { } first)
            Console.WriteLine($"  media of {first.PublicCode}: {string.Join(", ", (first.Media ?? Enumerable.Empty<RiftboundMediaDto>()).Select(m => $"{m.Type} ({m.Name})"))}");
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or FormatException or System.Text.Json.JsonException)
    {
        // The app keeps the art list it already has, and falls back to the old images.
        Console.Error.WriteLine($"Riot API content failed: {ex.Message}");
    }
}

// News first and on its own: if it fails, the decklists are still published (and vice versa).
try
{
    var news = await client.GetNewsAsync();
    if (news.Count == 0) throw new FormatException("No news found: refusing to publish an empty file.");
    var path = await NewsSnapshotWriter.WriteAsync(
        new NewsSnapshot(NewsSnapshot.CurrentVersion, "playriftbound.com", DateTimeOffset.UtcNow, news),
        outputDirectory);
    Console.WriteLine($"Wrote {news.Count} news to {path}");
}
catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or FormatException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine($"News failed: {ex.Message}");
}

try
{
    var urls = await client.GetTopDecksArticlesAsync();
    var articles = new List<(Uri, ArticlePage)>();
    foreach (var url in urls)
    {
        // One article at a time, with a pause: a handful of pages a day, gentle on Riot's site.
        articles.Add((url, await client.GetArticleAsync(url)));
        await Task.Delay(TimeSpan.FromMilliseconds(500));
    }

    var snapshot = MetaSnapshotBuilder.Build(articles, DateTimeOffset.UtcNow);
    var decks = snapshot.Events.Sum(e => e.Decks.Count);
    if (decks == 0) throw new FormatException("No decklists found: refusing to publish an empty file.");

    var path = await MetaSnapshotWriter.WriteAsync(snapshot, outputDirectory);
    Console.WriteLine($"Wrote {decks} decklists from {snapshot.Events.Count} events to {path}");
    foreach (var e in snapshot.Events) Console.WriteLine($"  {e.Date:yyyy-MM-dd} {e.Name}: {e.Decks.Count} decks, {e.Field.Count} legends in the field");
    return 0;
}
catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or FormatException or System.Text.Json.JsonException or System.Xml.XmlException)
{
    // The workflow publishes the prices anyway; the app keeps the decklists it already has.
    Console.Error.WriteLine($"Meta job failed: {ex.Message}");
    return 1;
}
