using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.BoxHarbor.Configuration;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.BoxHarbor.Horizon;

/// <summary>The filters On the Horizon goes by, and where they came from.</summary>
/// <param name="HiddenTags">Genre and tag ids to leave out (BoxHarbor's ids: -1 Anime, -2 Korean…).</param>
/// <param name="HideInTheatres">Leave out films still only in cinemas.</param>
/// <param name="Region">TMDb region for "in cinemas".</param>
/// <param name="FromBoxHarbor">True when BoxHarbor sent them, false for the plugin's own settings.</param>
public sealed record HorizonFilters(int[] HiddenTags, bool HideInTheatres, string Region, bool FromBoxHarbor);

/// <summary>
/// Reads On the Horizon's filters from BoxHarbor (GET /api/panels/filters), so
/// the TV hides what the website hides: change Hidden genres once, in
/// BoxHarbor, and both follow. On the Dell, Jellyfin shares BoxHarbor's
/// network and asks it at 127.0.0.1:3000. Kept for 10 minutes; when BoxHarbor
/// doesn't answer, the plugin's own settings are used.
/// </summary>
public sealed class BoxHarborFilters
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<BoxHarborFilters> _logger;
    private (DateTimeOffset At, string Url, HorizonFilters Value)? _cached;

    /// <summary>Initializes a new instance of the <see cref="BoxHarborFilters"/> class.</summary>
    /// <param name="httpClientFactory">Jellyfin's HTTP clients.</param>
    /// <param name="logger">Logger.</param>
    public BoxHarborFilters(IHttpClientFactory httpClientFactory, ILogger<BoxHarborFilters> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>
    /// The filters in force, as a short string, for the channel's cache key:
    /// BoxHarbor's last answer, or the plugin's own settings as they are now,
    /// so changing either shows at the channel's next refresh.
    /// </summary>
    public string Signature
    {
        get
        {
            var config = Plugin.Instance?.Configuration;
            var cached = _cached;
            var f = cached is not null && cached.Value.Value.FromBoxHarbor && cached.Value.Url == UrlOf(config)
                ? cached.Value.Value
                : config is null ? null : Own(config);
            return f is null
                ? "none"
                : $"{(f.FromBoxHarbor ? "bh" : "own")}{string.Join('.', f.HiddenTags)}{(f.HideInTheatres ? "c" : string.Empty)}{f.Region}";
        }
    }

    private static string UrlOf(PluginConfiguration? config) => (config?.BoxHarborUrl ?? string.Empty).Trim().TrimEnd('/');

    private static HorizonFilters Own(PluginConfiguration config) => new(
        config.HiddenTags ?? Array.Empty<int>(),
        config.HideInTheatres,
        string.IsNullOrWhiteSpace(config.Region) ? "US" : config.Region.Trim().ToUpperInvariant(),
        false);

    /// <summary>BoxHarbor's filters, or the plugin's own when BoxHarbor isn't set or doesn't answer.</summary>
    /// <param name="config">The plugin's settings.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The filters to use.</returns>
    public async Task<HorizonFilters> GetAsync(PluginConfiguration config, CancellationToken cancellationToken)
    {
        var own = Own(config);
        var url = UrlOf(config);
        if (url.Length == 0)
        {
            return own;
        }

        var cached = _cached;
        if (cached is not null && cached.Value.Url == url && DateTimeOffset.UtcNow - cached.Value.At < CacheFor)
        {
            // While BoxHarbor is down, the plugin's own settings as they are
            // now, so a change on the dashboard shows at once.
            return cached.Value.Value.FromBoxHarbor ? cached.Value.Value : own;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Timeout);
            var client = _httpClientFactory.CreateClient();
            var sent = await client.GetFromJsonAsync<Wire>($"{url}/api/panels/filters", timeout.Token).ConfigureAwait(false);
            if (sent?.HiddenGenres is null)
            {
                throw new HttpRequestException("BoxHarbor sent no filters");
            }

            var value = new HorizonFilters(
                sent.HiddenGenres,
                sent.HideInTheatres ?? own.HideInTheatres,
                string.IsNullOrWhiteSpace(sent.Region) ? own.Region : sent.Region.Trim(),
                true);
            if (cached is null || !cached.Value.Value.FromBoxHarbor)
            {
                _logger.LogInformation("On the Horizon follows BoxHarbor's filters ({Url})", url);
            }

            _cached = (DateTimeOffset.UtcNow, url, value);
            return value;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            if (cached is null || cached.Value.Value.FromBoxHarbor)
            {
                _logger.LogWarning("BoxHarbor didn't send its filters ({Url}: {Error}); using the plugin's own", url, e.Message);
            }

            // The miss is kept for the same 10 minutes, so a down BoxHarbor
            // isn't asked on every page.
            _cached = (DateTimeOffset.UtcNow, url, own);
            return own;
        }
    }

    private sealed class Wire
    {
        [JsonPropertyName("hiddenGenres")]
        public int[]? HiddenGenres { get; set; }

        [JsonPropertyName("hideInTheatres")]
        public bool? HideInTheatres { get; set; }

        [JsonPropertyName("region")]
        public string? Region { get; set; }
    }
}
