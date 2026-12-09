using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.BoxHarbor.Panels;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Channels;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.MediaInfo;

namespace Jellyfin.Plugin.BoxHarbor.Horizon;

/// <summary>
/// On the Horizon as a Jellyfin channel, so every Jellyfin app shows it with
/// nothing installed on the device: the official Roku app, web, phones and
/// TVs list it under Channels. Same titles as the Roku panel row. A film
/// that's already in a library plays from its file; anything else is a
/// poster and a summary saying to get it from BoxHarbor.
/// </summary>
public sealed class HorizonChannel : IChannel, IHasCacheKey
{
    private readonly HorizonPanel _horizon;
    private readonly ILibraryManager _libraryManager;
    private readonly BoxHarborFilters _filters;
    private readonly IUserManager _userManager;
    private readonly BoxHarborReleases _releases;
    private readonly IServerApplicationHost _appHost;

    /// <summary>Initializes a new instance of the <see cref="HorizonChannel"/> class.</summary>
    /// <param name="panels">The registered panels; On the Horizon is the one used.</param>
    /// <param name="libraryManager">Jellyfin's library, for titles already owned.</param>
    /// <param name="filters">BoxHarbor's filters, whose last answer is part of the cache key.</param>
    /// <param name="userManager">Jellyfin's users: only admins get Get it.</param>
    /// <param name="releases">BoxHarbor's release lists, for Choose a release.</param>
    /// <param name="appHost">Jellyfin itself, for the address its own ffmpeg reaches it at.</param>
    public HorizonChannel(
        IEnumerable<IPanel> panels,
        ILibraryManager libraryManager,
        BoxHarborFilters filters,
        IUserManager userManager,
        BoxHarborReleases releases,
        IServerApplicationHost appHost)
    {
        _releases = releases;
        _appHost = appHost;
        _horizon = panels.OfType<HorizonPanel>().First();
        _libraryManager = libraryManager;
        _filters = filters;
        _userManager = userManager;
    }

    /// <inheritdoc />
    // Admins and everyone else get separate cached lists: only an admin's
    // films carry Get it with BoxHarbor.
    public string? GetCacheKey(string? userId)
        => Guid.TryParse(userId, out var id) && IsAdmin(id) ? "admin" : "user";

    /// <inheritdoc />
    public string Name => "On the Horizon";

    /// <inheritdoc />
    public string Description => "What's trending this week, as BoxHarbor's On the Horizon shows it.";

    /// <inheritdoc />
    // Changes every hour, so Jellyfin asks for the list again at most hourly.
    // The leading number goes up when the channel's shape changes (2: the
    // Movies and TV Shows folders; 3: their own pictures), so a new build
    // drops the cached list (8: Get it links use Jellyfin's own address).
    // The last filters BoxHarbor sent are part of it too, so hiding a genre
    // there shows on the TV at the next refresh rather than the next hour.
    public string DataVersion => "8-" + DateTime.UtcNow.ToString("yyyyMMddHH", CultureInfo.InvariantCulture) + "-" + _filters.Signature;

    /// <inheritdoc />
    public string HomePageUrl => "https://github.com/chrislanejones/boxharbor-jellyfin-plugin";

    /// <inheritdoc />
    public ChannelParentalRating ParentalRating => ChannelParentalRating.GeneralAudience;

    /// <inheritdoc />
    public InternalChannelFeatures GetChannelFeatures() => new()
    {
        MediaTypes = new List<ChannelMediaType> { ChannelMediaType.Video },
        ContentTypes = new List<ChannelMediaContentType> { ChannelMediaContentType.Movie, ChannelMediaContentType.Episode },
        MaxPageSize = 120,
    };

    /// <inheritdoc />
    public bool IsEnabledFor(string userId)
        => (Plugin.Instance?.Configuration ?? new Configuration.PluginConfiguration()).HorizonEnabled;

    /// <inheritdoc />
    // The channel opens on two folders, so Movies and TV Shows are one click
    // apart in every Jellyfin app; each folder holds that kind's titles.
    public async Task<ChannelItemResult> GetChannelItems(InternalChannelItemQuery query, CancellationToken cancellationToken)
    {
        // Not the Roku row's 40: each folder gets as many as TMDb's trending
        // list holds after the filters, up to ChannelPerKind.
        var perKind = Math.Clamp((Plugin.Instance?.Configuration ?? new Configuration.PluginConfiguration()).ChannelPerKind, 1, 120);
        var titles = await _horizon.GetChannelItemsAsync(query.UserId, perKind, cancellationToken).ConfigureAwait(false);
        var admin = IsAdmin(query.UserId);

        // Inside one film's folder (admins, films not owned yet): Get it, and
        // Choose a release.
        if (admin && query.FolderId is not null && query.FolderId.StartsWith(FilmFolderPrefix, StringComparison.Ordinal))
        {
            var film = titles.FirstOrDefault(t => t.Kind == "movie" && FilmFolderPrefix + t.Id == query.FolderId);
            var inside = film is null ? new List<ChannelItemInfo>() : new List<ChannelItemInfo> { GetItItem(film), ChooseFolder(film) };
            return new ChannelItemResult { Items = inside, TotalRecordCount = inside.Count };
        }

        // Choose a release: BoxHarbor searches the trackers now, as a title
        // page does. Playing one of these downloads that exact release.
        if (admin && query.FolderId is not null && query.FolderId.StartsWith(ChooseFolderPrefix, StringComparison.Ordinal))
        {
            var film = titles.FirstOrDefault(t => t.Kind == "movie" && ChooseFolderPrefix + t.Id == query.FolderId);
            var found = film is null
                ? new List<ChannelItemInfo>()
                : (await _releases.ForFilmAsync(film.TmdbId, film.Title, Year(film), cancellationToken).ConfigureAwait(false))
                    .Select(r => ReleaseItem(film, r)).ToList();
            return new ChannelItemResult { Items = found, TotalRecordCount = found.Count };
        }

        var kind = query.FolderId switch
        {
            MoviesFolder => "movie",
            ShowsFolder => "tv",
            _ => null,
        };
        var items = kind is null
            ? Folders(titles)
            : titles.Where(t => t.Kind == kind)
                .Select(t => admin && t.Kind == "movie" && OwnedFile(t) is null ? FilmFolder(t) : ToChannelItem(t))
                .ToList();
        return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
    }

    // --- Get it with BoxHarbor (films, admins only) ---------------------------
    // A film not owned yet is a folder holding one entry, Get it with BoxHarbor.
    // Its video is the plugin's /BoxHarbor/Get address: Jellyfin's ffmpeg
    // fetches it only when the entry is played, and that fetch is what tells
    // BoxHarbor (Api/GetItController). Opening or browsing never does.

    private const string FilmFolderPrefix = "film-";
    private const string ChooseFolderPrefix = "choose-";

    private static ChannelItemInfo ChooseFolder(PanelItem t) => new()
    {
        Id = ChooseFolderPrefix + t.Id,
        Name = "Choose a release",
        Type = ChannelItemType.Folder,
        FolderType = ChannelFolderType.Container,
        ImageUrl = ArtFile("horizon-choose.png") ?? t.PosterUrl,
        Overview = $"Pick the quality and tracker for {t.Title}. Opening this searches your trackers, which can take a few seconds; nothing downloads until you press Play on one.",
        DateModified = DateTime.UtcNow,
    };

    private ChannelItemInfo ReleaseItem(PanelItem film, FilmRelease r) => CardItem(
        "release-" + r.Id,
        r.Label(),
        $"Press Play to download this release of {film.Title}.\n\n{r.Name}",
        film.PosterUrl,
        $"{OwnAddress()}/BoxHarbor/Get/release/{Uri.EscapeDataString(r.Id)}.mp4?sig={Api.GetItController.SignRelease(r.Id)}");

    /// <summary>
    /// Where Jellyfin's own ffmpeg reaches Jellyfin: plain HTTP on its own port,
    /// with its base URL, as Jellyfin's settings have them. Not a fixed
    /// 127.0.0.1:8096, which broke Get it on any other port or base URL.
    /// </summary>
    private string OwnAddress()
    {
        try
        {
            var url = _appHost.GetApiUrlForLocalAccess(null, false);
            if (!string.IsNullOrEmpty(url))
            {
                return url.TrimEnd('/');
            }
        }
        catch (InvalidOperationException)
        {
            // Not listening yet; fall through to Jellyfin's default.
        }

        return "http://127.0.0.1:8096";
    }

    private static readonly long CardTicks = TimeSpan.FromSeconds(5).Ticks;

    private bool IsAdmin(Guid userId)
    {
        if (userId == Guid.Empty)
        {
            return false;
        }

        var user = _userManager.GetUserById(userId);
        return user is not null && _userManager.GetUserDto(user).Policy?.IsAdministrator == true;
    }

    private static ChannelItemInfo FilmFolder(PanelItem t) => new()
    {
        Id = FilmFolderPrefix + t.Id,
        Name = t.Title,
        Type = ChannelItemType.Folder,
        FolderType = ChannelFolderType.Container,
        ImageUrl = t.PosterUrl,
        ProductionYear = Year(t),
        Overview = Summary(t, false),
        DateModified = DateTime.UtcNow,
    };

    private ChannelItemInfo GetItItem(PanelItem t)
    {
        var year = Year(t);
        var query = $"sig={Api.GetItController.Sign(t.TmdbId)}&title={Uri.EscapeDataString(t.Title)}"
            + (year is null ? string.Empty : $"&year={year.Value.ToString(CultureInfo.InvariantCulture)}")
            + (t.PosterUrl is null ? string.Empty : $"&poster={Uri.EscapeDataString(t.PosterUrl)}");
        return CardItem(
            "get-" + t.Id,
            "Get it with BoxHarbor",
            $"Press Play to have BoxHarbor download {t.Title}. It goes on the Auto Pilot list, which grabs the best release at your usual quality, and shows up in your Movies library when it's done.",
            ArtFile("horizon-get.png") ?? t.PosterUrl,
            $"{OwnAddress()}/BoxHarbor/Get/{t.TmdbId.ToString(CultureInfo.InvariantCulture)}.mp4?{query}");
    }

    /// <summary>
    /// An entry whose "video" is a plugin address: Jellyfin's ffmpeg fetches it
    /// only when the entry is played, and that fetch is the click.
    /// </summary>
    private static ChannelItemInfo CardItem(string id, string name, string overview, string? image, string address)
    {
        var item = new ChannelItemInfo
        {
            Id = id,
            Name = name,
            Type = ChannelItemType.Media,
            MediaType = ChannelMediaType.Video,
            ContentType = ChannelMediaContentType.Clip,
            ImageUrl = image,
            Overview = overview,
            RunTimeTicks = CardTicks,
            DateModified = DateTime.UtcNow,
        };
        item.MediaSources.Add(new MediaSourceInfo
        {
            Id = id,
            // Jellyfin's own address (OwnAddress): its ffmpeg fetches it.
            Path = address,
            Protocol = MediaProtocol.Http,
            Container = "mp4",
            IsRemote = true,
            // Not played straight by the TV (it can't reach 127.0.0.1 here), and
            // never probed while browsing: the streams are described below.
            SupportsDirectPlay = false,
            SupportsDirectStream = true,
            SupportsTranscoding = true,
            SupportsProbing = false,
            RunTimeTicks = CardTicks,
            MediaStreams = new List<MediaStream>
            {
                new() { Type = MediaStreamType.Video, Codec = "h264", Width = 1280, Height = 720, Index = 0, IsDefault = true },
                new() { Type = MediaStreamType.Audio, Codec = "aac", Channels = 2, SampleRate = 48000, Index = 1, IsDefault = true },
            },
        });
        return item;
    }

    private static int? Year(PanelItem t)
        => int.TryParse(t.Year, NumberStyles.Integer, CultureInfo.InvariantCulture, out var y) ? y : null;

    // New ids when a folder's picture changes: Jellyfin keeps a folder's first
    // picture and never asks again.
    private const string MoviesFolder = "horizon-movies-2";
    private const string ShowsFolder = "horizon-tv-2";

    /// <summary>Movies and TV Shows, each with its own On the Horizon picture.</summary>
    private static List<ChannelItemInfo> Folders(IReadOnlyList<PanelItem> titles)
    {
        ChannelItemInfo Folder(string id, string name, string kind, string art) => new()
        {
            Id = id,
            Name = name,
            Type = ChannelItemType.Folder,
            FolderType = ChannelFolderType.Container,
            ImageUrl = ArtFile(art) ?? titles.FirstOrDefault(t => t.Kind == kind)?.PosterUrl,
            Overview = $"{titles.Count(t => t.Kind == kind).ToString(CultureInfo.InvariantCulture)} trending this week.",
            DateModified = DateTime.UtcNow,
        };

        return new List<ChannelItemInfo>
        {
            Folder(MoviesFolder, "Movies", "movie", "horizon-movies.png"),
            Folder(ShowsFolder, "TV Shows", "tv", "horizon-tv.png"),
        };
    }

    /// <summary>
    /// A folder picture, written from the plugin into its own data folder:
    /// Jellyfin takes a channel folder's picture as a link or a file path, and
    /// the file keeps it working with no network. Null if it can't be written.
    /// </summary>
    private static string? ArtFile(string name)
    {
        var dir = Plugin.Instance?.DataFolderPath;
        if (string.IsNullOrEmpty(dir))
        {
            return null;
        }

        var path = Path.Combine(dir, name);
        try
        {
            using var art = typeof(HorizonChannel).Assembly.GetManifestResourceStream($"Jellyfin.Plugin.BoxHarbor.Horizon.{name}");
            if (art is null)
            {
                return null;
            }

            if (!File.Exists(path) || new FileInfo(path).Length != art.Length)
            {
                Directory.CreateDirectory(dir);
                using var file = File.Create(path);
                art.CopyTo(file);
            }

            return path;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    // The tile in My Media: the horizon icon, "On the Horizon", a brass rule,
    // "What's streaming". One 16:9 picture serves both kinds Jellyfin asks for.
    public Task<DynamicImageResponse> GetChannelImage(ImageType type, CancellationToken cancellationToken)
    {
        var stream = typeof(HorizonChannel).Assembly.GetManifestResourceStream("Jellyfin.Plugin.BoxHarbor.Horizon.horizon.png");
        return Task.FromResult(stream is null
            ? new DynamicImageResponse { HasImage = false }
            : new DynamicImageResponse { HasImage = true, Stream = stream, Format = ImageFormat.Png, Protocol = MediaProtocol.File });
    }

    /// <inheritdoc />
    public IEnumerable<ImageType> GetSupportedChannelImages() => new[] { ImageType.Primary, ImageType.Thumb };

    private ChannelItemInfo ToChannelItem(PanelItem t)
    {
        var owned = OwnedFile(t);
        var item = new ChannelItemInfo
        {
            Id = t.Id,
            Name = t.Title,
            Type = ChannelItemType.Media,
            MediaType = ChannelMediaType.Video,
            ContentType = t.Kind == "movie" ? ChannelMediaContentType.Movie : ChannelMediaContentType.Episode,
            ImageUrl = t.PosterUrl,
            ProductionYear = int.TryParse(t.Year, NumberStyles.Integer, CultureInfo.InvariantCulture, out var y) ? y : null,
            Overview = Summary(t, owned is not null),
            DateCreated = DateTime.UtcNow,
            DateModified = DateTime.UtcNow,
        };
        item.ProviderIds[MetadataProvider.Tmdb.ToString()] = t.TmdbId.ToString(CultureInfo.InvariantCulture);
        if (owned is not null)
        {
            item.MediaSources.Add(new MediaSourceInfo
            {
                Id = t.LibraryItemId,
                Path = owned,
                Protocol = MediaProtocol.File,
                Container = Path.GetExtension(owned).TrimStart('.'),
                IsRemote = false,
                SupportsDirectPlay = true,
                SupportsDirectStream = true,
                SupportsTranscoding = true,
            });
        }

        return item;
    }

    /// <summary>The library file for an owned film; a series has no single file.</summary>
    private string? OwnedFile(PanelItem t)
    {
        if (t.Kind != "movie" || t.LibraryItemId is null || !Guid.TryParse(t.LibraryItemId, out var id))
        {
            return null;
        }

        var path = _libraryManager.GetItemById(id)?.Path;
        return string.IsNullOrEmpty(path) || !File.Exists(path) ? null : path;
    }

    private static string Summary(PanelItem t, bool playable)
    {
        var kind = t.Kind == "movie" ? "Film" : "Series";
        var head = t.Year is null ? kind : $"{kind} · {t.Year}";
        var where = playable
            ? "In your library."
            : t.LibraryItemId is not null
                ? "In your library: find it under your shows."
                : "Not on the server yet: get it from BoxHarbor's On the Horizon.";
        return $"{head}. {where}\n\n{t.Overview}".TrimEnd();
    }
}
