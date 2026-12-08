using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.BoxHarbor.Horizon;

/// <summary>One release BoxHarbor found for a film.</summary>
public sealed class FilmRelease
{
    /// <summary>Gets or sets BoxHarbor's id for it, good for two hours.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets "2160p", "1080p", "720p", "480p" or "Other".</summary>
    [JsonPropertyName("quality")]
    public string Quality { get; set; } = string.Empty;

    /// <summary>Gets or sets the tracker it came from.</summary>
    [JsonPropertyName("indexer")]
    public string Indexer { get; set; } = string.Empty;

    /// <summary>Gets or sets its size in bytes.</summary>
    [JsonPropertyName("sizeBytes")]
    public long SizeBytes { get; set; }

    /// <summary>Gets or sets its seeders, if the tracker says.</summary>
    [JsonPropertyName("seeders")]
    public int? Seeders { get; set; }

    /// <summary>Gets or sets the non-English audio its name advertises, if any.</summary>
    [JsonPropertyName("language")]
    public string? Language { get; set; }

    /// <summary>Gets or sets the release's own name.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>One line for the TV: "4K · 1337x · 18.2 GB · 412 seeds".</summary>
    /// <returns>The label.</returns>
    public string Label()
    {
        var quality = Quality switch
        {
            "2160p" => "4K",
            "Other" => "Unlabeled",
            _ => Quality,
        };
        var size = SizeBytes >= 1_000_000_000
            ? (SizeBytes / 1e9).ToString("0.0", CultureInfo.InvariantCulture) + " GB"
            : (SizeBytes / 1e6).ToString("0", CultureInfo.InvariantCulture) + " MB";
        var parts = new List<string> { quality, Indexer, size };
        if (Seeders is not null)
        {
            parts.Add(Seeders.Value.ToString(CultureInfo.InvariantCulture) + " seeds");
        }

        if (!string.IsNullOrEmpty(Language))
        {
            parts.Add(Language);
        }

        return string.Join(" · ", parts);
    }
}

/// <summary>
/// Asks BoxHarbor for a film's releases (GET /api/panels/releases): its
/// search, filters and ranking, as on a title page on the website. Opening
/// Choose a release runs the search; nothing downloads until one is played.
/// </summary>
public sealed class BoxHarborReleases
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<BoxHarborReleases> _logger;

    /// <summary>Initializes a new instance of the <see cref="BoxHarborReleases"/> class.</summary>
    /// <param name="httpClientFactory">Jellyfin's HTTP clients.</param>
    /// <param name="logger">Logger.</param>
    public BoxHarborReleases(IHttpClientFactory httpClientFactory, ILogger<BoxHarborReleases> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>The film's releases, best first within each quality; empty if BoxHarbor didn't answer.</summary>
    /// <param name="tmdbId">The film.</param>
    /// <param name="title">Its title.</param>
    /// <param name="year">Its year, if known.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The releases.</returns>
    public async Task<IReadOnlyList<FilmRelease>> ForFilmAsync(int tmdbId, string title, int? year, CancellationToken cancellationToken)
    {
        var url = (Plugin.Instance?.Configuration.BoxHarborUrl ?? string.Empty).Trim().TrimEnd('/');
        if (url.Length == 0)
        {
            return Array.Empty<FilmRelease>();
        }

        var query = $"tmdbId={tmdbId.ToString(CultureInfo.InvariantCulture)}&title={Uri.EscapeDataString(title)}"
            + (year is null ? string.Empty : $"&year={year.Value.ToString(CultureInfo.InvariantCulture)}");
        try
        {
            // A search asks every tracker: Prowlarr's own limit is 60 s.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            var found = await _httpClientFactory.CreateClient()
                .GetFromJsonAsync<List<FilmRelease>>($"{url}/api/panels/releases?{query}", timeout.Token)
                .ConfigureAwait(false);
            return found ?? new List<FilmRelease>();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            _logger.LogWarning("BoxHarbor didn't list releases for {Title}: {Error}", title, e.Message);
            return Array.Empty<FilmRelease>();
        }
    }
}
