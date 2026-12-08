using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.BoxHarbor.Configuration;
using Jellyfin.Plugin.BoxHarbor.Panels;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.BoxHarbor.Horizon;

/// <summary>
/// On the Horizon: what's trending this week on TMDb, films and series mixed
/// by rank, as BoxHarbor's mixed board shows it. Titles still in cinemas and
/// titles carrying a hidden tag are left out. A title already in one of the
/// user's libraries carries its Jellyfin id so the Roku app can open it.
/// </summary>
public sealed class HorizonPanel : IPanel
{
    private readonly TmdbClient _tmdb;
    private readonly ILibraryManager _libraryManager;
    private readonly IUserManager _userManager;
    private readonly BoxHarborFilters _filters;

    /// <summary>Initializes a new instance of the <see cref="HorizonPanel"/> class.</summary>
    /// <param name="tmdb">TMDb client.</param>
    /// <param name="libraryManager">Jellyfin's library.</param>
    /// <param name="userManager">Jellyfin's users.</param>
    /// <param name="filters">BoxHarbor's filters, with the plugin's own as the fallback.</param>
    public HorizonPanel(TmdbClient tmdb, ILibraryManager libraryManager, IUserManager userManager, BoxHarborFilters filters)
    {
        _tmdb = tmdb;
        _libraryManager = libraryManager;
        _userManager = userManager;
        _filters = filters;
    }

    /// <inheritdoc />
    public string Id => "horizon";

    /// <inheritdoc />
    public string Title => "On the Horizon";

    /// <inheritdoc />
    public bool IsEnabled(PluginConfiguration config) => config.HorizonEnabled;

    /// <inheritdoc />
    public async Task<IReadOnlyList<PanelItem>> GetItemsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var config = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        if (string.IsNullOrWhiteSpace(config.TmdbToken))
        {
            return Array.Empty<PanelItem>();
        }

        var token = config.TmdbToken.Trim();
        // BoxHarbor's Hidden genres when it answers, the plugin's own otherwise.
        var filters = await _filters.GetAsync(config, cancellationToken).ConfigureAwait(false);
        var moviesTask = _tmdb.TrendingAsync(token, "movie", cancellationToken);
        var showsTask = _tmdb.TrendingAsync(token, "tv", cancellationToken);
        var theatresTask = filters.HideInTheatres
            ? _tmdb.NowPlayingAsync(token, filters.Region, cancellationToken)
            : Task.FromResult<IReadOnlySet<int>>(new HashSet<int>());
        await Task.WhenAll(moviesTask, showsTask, theatresTask).ConfigureAwait(false);

        var theatres = theatresTask.Result;
        var hidden = filters.HiddenTags;
        var rowLength = Math.Clamp(config.RowLength, 1, 120);

        var titles = Select(moviesTask.Result, showsTask.Result, theatres, hidden)
            .Where(t => t.PosterUrl is not null)
            .Take(rowLength)
            .ToList();

        // The user's type moved between Jellyfin versions (Jellyfin.Data in
        // 10.10, Jellyfin.Database in 10.11+), so it is never named here.
        var user = _userManager.GetUserById(userId);
        return titles.Select(t => new PanelItem
        {
            Id = $"{t.Kind}-{t.TmdbId.ToString(CultureInfo.InvariantCulture)}",
            TmdbId = t.TmdbId,
            Kind = t.Kind,
            Title = t.Title,
            Year = t.Year,
            Overview = t.Overview,
            PosterUrl = t.PosterUrl,
            LibraryItemId = user is null ? null : FindInLibrary(new InternalItemsQuery(user), t),
        }).ToList();
    }

    /// <summary>
    /// The row's rule, apart from fetching: films and series interleaved by
    /// rank, then films in cinemas and hidden tags left out.
    /// </summary>
    /// <param name="movies">Trending films, best first.</param>
    /// <param name="shows">Trending series, best first.</param>
    /// <param name="inTheatres">TMDb ids of films in cinemas (empty to keep them).</param>
    /// <param name="hidden">Hidden tags.</param>
    /// <returns>Titles in row order.</returns>
    public static IEnumerable<TmdbTitle> Select(
        IReadOnlyList<TmdbTitle> movies,
        IReadOnlyList<TmdbTitle> shows,
        IReadOnlySet<int> inTheatres,
        IReadOnlyCollection<int> hidden)
    {
        for (var i = 0; i < Math.Max(movies.Count, shows.Count); i++)
        {
            if (i < movies.Count && Keep(movies[i]))
            {
                yield return movies[i];
            }

            if (i < shows.Count && Keep(shows[i]))
            {
                yield return shows[i];
            }
        }

        // Only films play in cinemas; a series is always watchable at home.
        bool Keep(TmdbTitle t)
            => !(t.Kind == "movie" && inTheatres.Contains(t.TmdbId)) && !Tags.IsHidden(t.Tags, hidden);
    }

    private string? FindInLibrary(InternalItemsQuery query, TmdbTitle title)
    {
        query.IncludeItemTypes = new[] { title.Kind == "movie" ? BaseItemKind.Movie : BaseItemKind.Series };
        query.HasAnyProviderId = new Dictionary<string, string>
        {
            [MetadataProvider.Tmdb.ToString()] = title.TmdbId.ToString(CultureInfo.InvariantCulture),
        };
        query.Recursive = true;
        query.Limit = 1;
        var match = _libraryManager.GetItemList(query).FirstOrDefault();
        return match?.Id.ToString("N", CultureInfo.InvariantCulture);
    }
}
