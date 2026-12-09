using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.BoxHarbor.Api;

/// <summary>
/// Get it with BoxHarbor. The On the Horizon channel gives each film it lists
/// for an admin a "Get it with BoxHarbor" entry whose video is this address.
/// Jellyfin fetches it only when that entry is played, never while someone is
/// just browsing, so pressing Play is the click: the film goes on BoxHarbor's
/// Auto Pilot list (POST /api/panels/get) and a 5-second "Added to BoxHarbor"
/// card plays.
///
/// Open without a Jellyfin sign-in, because Jellyfin's own ffmpeg fetches it,
/// so every link carries a signature made with the plugin's secret: a link
/// for one film can't be edited into a link for another.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("BoxHarbor/Get")]
public class GetItController : ControllerBase
{
    // ffmpeg asks for a file more than once (ranges, a retry): BoxHarbor is
    // told once per film per ten minutes.
    private static readonly ConcurrentDictionary<int, DateTimeOffset> Told = new();
    private static readonly TimeSpan TellOnceFor = TimeSpan.FromMinutes(10);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<GetItController> _logger;

    /// <summary>Initializes a new instance of the <see cref="GetItController"/> class.</summary>
    /// <param name="httpClientFactory">Jellyfin's HTTP clients.</param>
    /// <param name="logger">Logger.</param>
    public GetItController(IHttpClientFactory httpClientFactory, ILogger<GetItController> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    /// <summary>The signature for one film's Get it link, made with the plugin's secret.</summary>
    /// <param name="tmdbId">The film.</param>
    /// <returns>Hex, 32 characters.</returns>
    public static string Sign(int tmdbId) => SignSubject("get-it:" + tmdbId.ToString(CultureInfo.InvariantCulture));

    /// <summary>The signature for one release's link.</summary>
    /// <param name="releaseId">BoxHarbor's id for the release.</param>
    /// <returns>Hex, 32 characters.</returns>
    public static string SignRelease(string releaseId) => SignSubject("release:" + releaseId);

    private static string SignSubject(string subject)
    {
        var plugin = Plugin.Instance;
        var config = plugin?.Configuration;
        if (config is null)
        {
            return string.Empty;
        }

        if (string.IsNullOrEmpty(config.GetItSecret))
        {
            config.GetItSecret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            plugin!.SaveConfiguration();
        }

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(config.GetItSecret));
        var mac = hmac.ComputeHash(Encoding.UTF8.GetBytes(subject));
        return Convert.ToHexString(mac, 0, 16).ToLowerInvariant();
    }

    /// <summary>Puts the film on BoxHarbor's list, then plays the Added card.</summary>
    /// <param name="tmdbId">The film's TMDb id.</param>
    /// <param name="sig">The link's signature.</param>
    /// <param name="title">The film's title.</param>
    /// <param name="year">Its year, if known.</param>
    /// <param name="poster">Its TMDb poster address, if any.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The card, as MP4.</returns>
    [HttpGet("{tmdbId:int}.mp4")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult> GetIt(
        [FromRoute] int tmdbId,
        [FromQuery] string sig,
        [FromQuery] string title,
        [FromQuery] int? year,
        [FromQuery] string? poster,
        CancellationToken cancellationToken)
    {
        if (!Valid(sig, Sign(tmdbId)))
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        if (Remember(Told, tmdbId))
        {
            await TellBoxHarbor(tmdbId, title, year, poster, cancellationToken).ConfigureAwait(false);
        }

        return Card();
    }

    /// <summary>Downloads the release picked in Choose a release, then plays the Added card.</summary>
    /// <param name="releaseId">BoxHarbor's id for the release.</param>
    /// <param name="sig">The link's signature.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>The card, as MP4.</returns>
    [HttpGet("release/{releaseId}.mp4")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult> GetRelease([FromRoute] string releaseId, [FromQuery] string sig, CancellationToken cancellationToken)
    {
        if (!Valid(sig, SignRelease(releaseId)))
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        var url = (Plugin.Instance?.Configuration.BoxHarborUrl ?? string.Empty).Trim().TrimEnd('/');
        if (url.Length == 0)
        {
            _logger.LogWarning("Choose a release: no BoxHarbor address in the plugin's settings");
        }
        else if (Remember(Released, releaseId))
        {
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                using var res = await _httpClientFactory.CreateClient()
                    .PostAsJsonAsync($"{url}/api/panels/grab", new { id = releaseId }, timeout.Token)
                    .ConfigureAwait(false);
                _logger.LogInformation("Choose a release: {Id} → HTTP {Status}", releaseId, (int)res.StatusCode);

                // 409 is BoxHarbor's settled "no": already downloading, or the
                // release has gone stale. Anything else unsuccessful can be tried
                // again with another press of Play.
                if (!res.IsSuccessStatusCode && res.StatusCode != System.Net.HttpStatusCode.Conflict)
                {
                    Released.TryRemove(releaseId, out _);
                }
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                Released.TryRemove(releaseId, out _);
                _logger.LogWarning("Choose a release: {Id} didn't reach BoxHarbor ({Error})", releaseId, e.Message);
            }
        }

        return Card();
    }

    // A release is sent to BoxHarbor once per ten minutes, however many times
    // ffmpeg asks (BoxHarbor's ids last two hours).
    private static readonly ConcurrentDictionary<string, DateTimeOffset> Released = new(StringComparer.Ordinal);

    /// <summary>
    /// True the first time a key is seen in ten minutes, and marks it seen.
    /// Atomic, so ffmpeg's parallel range requests tell BoxHarbor once. Old
    /// marks are dropped as it goes, so neither list grows for ever.
    /// </summary>
    private static bool Remember<TKey>(ConcurrentDictionary<TKey, DateTimeOffset> seen, TKey key)
        where TKey : notnull
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var (k, at) in seen)
        {
            if (now - at > TellOnceFor)
            {
                seen.TryRemove(new KeyValuePair<TKey, DateTimeOffset>(k, at));
            }
        }

        return seen.TryAdd(key, now);
    }

    private static bool Valid(string? sig, string expected)
        => expected.Length > 0 && sig is not null && sig.Length == expected.Length
           && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(sig), Encoding.ASCII.GetBytes(expected));

    private ActionResult Card()
    {
        var card = typeof(GetItController).Assembly.GetManifestResourceStream("Jellyfin.Plugin.BoxHarbor.Horizon.added.mp4");
        return card is null ? NotFound() : File(card, "video/mp4", enableRangeProcessing: true);
    }

    private async Task TellBoxHarbor(int tmdbId, string title, int? year, string? poster, CancellationToken cancellationToken)
    {
        var url = (Plugin.Instance?.Configuration.BoxHarborUrl ?? string.Empty).Trim().TrimEnd('/');
        if (url.Length == 0)
        {
            Told.TryRemove(tmdbId, out _);
            _logger.LogWarning("Get it with BoxHarbor: no BoxHarbor address in the plugin's settings");
            return;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var res = await _httpClientFactory.CreateClient()
                .PostAsJsonAsync($"{url}/api/panels/get", new { tmdbId, title, year, posterUrl = poster }, timeout.Token)
                .ConfigureAwait(false);
            _logger.LogInformation("Get it with BoxHarbor: {Title} ({TmdbId}) → HTTP {Status}", title, tmdbId, (int)res.StatusCode);

            // Not added (BoxHarbor refused or failed): let the next Play try again.
            if (!res.IsSuccessStatusCode)
            {
                Told.TryRemove(tmdbId, out _);
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            Told.TryRemove(tmdbId, out _);
            _logger.LogWarning("Get it with BoxHarbor: {Title} didn't reach BoxHarbor ({Error})", title, e.Message);
        }
    }
}
