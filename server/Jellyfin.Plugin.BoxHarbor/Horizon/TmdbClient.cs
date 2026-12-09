using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Net;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.BoxHarbor.Horizon;

/// <summary>
/// TMDb trending and the cinema slate, fetched the way BoxHarbor's
/// src/services/metadata/index.ts does: six pages of the week's trending per
/// kind (up to 120 titles), deduplicated, and three pages of now-playing.
/// Results are kept an hour; trending of the week moves slowly.
/// </summary>
public sealed class TmdbClient
{
    /// <summary>w342 is sharp enough for a poster row.</summary>
    public const string ImageBase = "https://image.tmdb.org/t/p/w342";

    private const string ApiBase = "https://api.themoviedb.org/3";
    private const int TrendingPages = 6;
    private const int MaxItems = 120;
    private const int NowPlayingPages = 3;
    private static readonly TimeSpan CacheFor = TimeSpan.FromHours(1);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<TmdbClient> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Dictionary<string, (DateTimeOffset At, object Value)> _cache = new(StringComparer.Ordinal);

    /// <summary>Initializes a new instance of the <see cref="TmdbClient"/> class.</summary>
    /// <param name="httpClientFactory">Jellyfin's HTTP clients.</param>
    /// <param name="logger">Logger.</param>
    public TmdbClient(IHttpClientFactory httpClientFactory, ILogger<TmdbClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>The week's trending titles of one kind, best first.</summary>
    /// <param name="token">TMDb key.</param>
    /// <param name="kind">"movie" or "tv".</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Up to 120 titles; empty when TMDb is unreachable.</returns>
    public Task<IReadOnlyList<TmdbTitle>> TrendingAsync(string token, string kind, CancellationToken cancellationToken)
        => CachedAsync($"trending:{kind}:{token.GetHashCode(StringComparison.Ordinal)}", async () =>
        {
            var pages = await Task.WhenAll(Enumerable.Range(1, TrendingPages).Select(page =>
                PageAsync(token, $"trending/{kind}/week", new Dictionary<string, string> { ["page"] = page.ToString(System.Globalization.CultureInfo.InvariantCulture) }, cancellationToken))).ConfigureAwait(false);

            // TMDb re-ranks between requests, so a title can land on two pages
            // fetched together. The first sighting holds the better rank.
            var seen = new HashSet<int>();
            var titles = (IReadOnlyList<TmdbTitle>)pages
                .SelectMany(p => p ?? Array.Empty<TmdbResult>())
                .Where(r => seen.Add(r.Id))
                .Take(MaxItems)
                .Select(r => r.ToTitle(kind))
                .ToList();
            return (titles, pages.All(p => p is not null));
        });

    /// <summary>TMDb ids of the films in cinemas in a region.</summary>
    /// <param name="token">TMDb key.</param>
    /// <param name="region">ISO 3166-1 region, e.g. "US".</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The ids; empty when TMDb is unreachable.</returns>
    public Task<IReadOnlySet<int>> NowPlayingAsync(string token, string region, CancellationToken cancellationToken)
        => CachedAsync($"now:{region}:{token.GetHashCode(StringComparison.Ordinal)}", async () =>
        {
            var pages = await Task.WhenAll(Enumerable.Range(1, NowPlayingPages).Select(page =>
                PageAsync(
                    token,
                    "movie/now_playing",
                    new Dictionary<string, string>
                    {
                        ["page"] = page.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["region"] = region,
                    },
                    cancellationToken))).ConfigureAwait(false);
            var ids = (IReadOnlySet<int>)pages.SelectMany(p => p ?? Array.Empty<TmdbResult>()).Select(r => r.Id).ToHashSet();
            return (ids, pages.All(p => p is not null));
        });

    private async Task<T> CachedAsync<T>(string key, Func<Task<(T Value, bool Complete)>> load)
        where T : class
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_cache.TryGetValue(key, out var hit) && DateTimeOffset.UtcNow - hit.At < CacheFor)
            {
                return (T)hit.Value;
            }
        }
        finally
        {
            _lock.Release();
        }

        var (value, complete) = await load().ConfigureAwait(false);

        // Kept for an hour only when every page came back: a failed page
        // (TMDb down, a bad key, a timeout) would otherwise leave the list
        // short, or the cinema slate empty, until the hour is up.
        if (complete && value is System.Collections.ICollection { Count: > 0 })
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                _cache[key] = (DateTimeOffset.UtcNow, value);
            }
            finally
            {
                _lock.Release();
            }
        }

        return value;
    }

    /// <summary>One page of results, or null when TMDb didn't answer it.</summary>
    private async Task<IReadOnlyList<TmdbResult>?> PageAsync(
        string token,
        string path,
        Dictionary<string, string> query,
        CancellationToken cancellationToken)
    {
        // v4 read tokens are JWTs and go in a bearer header; v3 keys go in
        // the query string.
        var bearer = token.StartsWith("eyJ", StringComparison.Ordinal);
        if (!bearer)
        {
            query["api_key"] = token;
        }

        var qs = string.Join('&', query.Select(kv => $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{ApiBase}/{path}?{qs}");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (bearer)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        try
        {
            var client = _httpClientFactory.CreateClient(NamedClient.Default);
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("TMDb {Path} answered {Status}", path, (int)response.StatusCode);
                return null;
            }

            var page = await response.Content.ReadFromJsonAsync<TmdbPage>(cancellationToken).ConfigureAwait(false);
            return page?.Results ?? (IReadOnlyList<TmdbResult>)Array.Empty<TmdbResult>();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            _logger.LogWarning(ex, "TMDb {Path} failed", path);
            return null;
        }
    }

    private sealed class TmdbPage
    {
        [JsonPropertyName("results")]
        public List<TmdbResult>? Results { get; set; }
    }

    private sealed class TmdbResult
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("release_date")]
        public string? ReleaseDate { get; set; }

        [JsonPropertyName("first_air_date")]
        public string? FirstAirDate { get; set; }

        [JsonPropertyName("poster_path")]
        public string? PosterPath { get; set; }

        [JsonPropertyName("genre_ids")]
        public List<int>? GenreIds { get; set; }

        [JsonPropertyName("original_language")]
        public string? OriginalLanguage { get; set; }

        [JsonPropertyName("overview")]
        public string? Overview { get; set; }

        public TmdbTitle ToTitle(string kind)
        {
            var date = ReleaseDate ?? FirstAirDate ?? string.Empty;
            return new TmdbTitle(
                Id,
                kind,
                Title ?? Name ?? "Untitled",
                date.Length >= 4 ? date[..4] : null,
                string.IsNullOrEmpty(Overview) ? null : Overview,
                string.IsNullOrEmpty(PosterPath) ? null : ImageBase + PosterPath,
                Tags.WithTags(GenreIds ?? new List<int>(), OriginalLanguage));
        }
    }
}

/// <summary>A trending title as On the Horizon uses it.</summary>
/// <param name="TmdbId">TMDb id.</param>
/// <param name="Kind">"movie" or "tv".</param>
/// <param name="Title">Title or series name.</param>
/// <param name="Year">Release or first-air year.</param>
/// <param name="Overview">TMDb's synopsis.</param>
/// <param name="PosterUrl">Poster at w342, if TMDb has one.</param>
/// <param name="Tags">Genre ids plus anime and overseas tags.</param>
public sealed record TmdbTitle(int TmdbId, string Kind, string Title, string? Year, string? Overview, string? PosterUrl, int[] Tags);
