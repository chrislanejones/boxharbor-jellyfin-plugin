using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.BoxHarbor.Panels;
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
public sealed class HorizonChannel : IChannel
{
    private readonly IPanel _horizon;
    private readonly ILibraryManager _libraryManager;
    private readonly BoxHarborFilters _filters;

    /// <summary>Initializes a new instance of the <see cref="HorizonChannel"/> class.</summary>
    /// <param name="panels">The registered panels; On the Horizon is the one used.</param>
    /// <param name="libraryManager">Jellyfin's library, for titles already owned.</param>
    /// <param name="filters">BoxHarbor's filters, whose last answer is part of the cache key.</param>
    public HorizonChannel(IEnumerable<IPanel> panels, ILibraryManager libraryManager, BoxHarborFilters filters)
    {
        _horizon = panels.First(p => p.Id == "horizon");
        _libraryManager = libraryManager;
        _filters = filters;
    }

    /// <inheritdoc />
    public string Name => "On the Horizon";

    /// <inheritdoc />
    public string Description => "What's trending this week, as BoxHarbor's On the Horizon shows it.";

    /// <inheritdoc />
    // Changes every hour, so Jellyfin asks for the list again at most hourly.
    // The leading number goes up when the channel's shape changes (2: the
    // Movies and TV Shows folders; 3: their own pictures), so a new build
    // drops the cached list.
    // The last filters BoxHarbor sent are part of it too, so hiding a genre
    // there shows on the TV at the next refresh rather than the next hour.
    public string DataVersion => "4-" + DateTime.UtcNow.ToString("yyyyMMddHH", CultureInfo.InvariantCulture) + "-" + _filters.Signature;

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
        var titles = await _horizon.GetItemsAsync(query.UserId, cancellationToken).ConfigureAwait(false);
        var kind = query.FolderId switch
        {
            MoviesFolder => "movie",
            ShowsFolder => "tv",
            _ => null,
        };
        var items = kind is null
            ? Folders(titles)
            : titles.Where(t => t.Kind == kind).Select(ToChannelItem).ToList();
        return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
    }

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
