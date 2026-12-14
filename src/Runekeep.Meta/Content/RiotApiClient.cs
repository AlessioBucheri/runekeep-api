namespace Runekeep.Meta.Content;

/// <summary>
/// Calls the Riot Games API with the application's key (header X-Riot-Token).
/// The region is a regional route: "americas", "europe", "asia" or "sea".
/// </summary>
public sealed class RiotApiClient(HttpClient http, string apiKey, string region = "americas")
{
    /// <summary>Every set and card (riftbound-content-v1); during the beta only "en" is available.</summary>
    public async Task<RiftboundContentDto> GetRiftboundContentAsync(string locale = "en", CancellationToken ct = default)
    {
        var url = new Uri($"https://{region}.api.riotgames.com/riftbound/content/v1/contents?locale={Uri.EscapeDataString(locale)}");
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-Riot-Token", apiKey);
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        // The status code alone tells what went wrong (403: key or access, 429: rate limit); the body may not be JSON.
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Riot API answered {(int)response.StatusCode} {response.ReasonPhrase}.", null, response.StatusCode);
        return RiftboundContent.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
    }
}
