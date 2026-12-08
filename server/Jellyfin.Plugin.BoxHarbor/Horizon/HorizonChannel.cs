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

    /// <summary>Initializes a new instance of the <see cref="HorizonChannel"/> class.</summary>
    /// <param name="panels">The registered panels; On the Horizon is the one used.</param>
    /// <param name="libraryManager">Jellyfin's library, for titles already owned.</param>
    public HorizonChannel(IEnumerable<IPanel> panels, ILibraryManager libraryManager)
    {
        _horizon = panels.First(p => p.Id == "horizon");
        _libraryManager = libraryManager;
    }

    /// <inheritdoc />
    public string Name => "On the Horizon";

    /// <inheritdoc />
    public string Description => "What's trending this week, as BoxHarbor's On the Horizon shows it.";

    /// <inheritdoc />
    // Changes every hour, so Jellyfin asks for the list again at most hourly.
    public string DataVersion => DateTime.UtcNow.ToString("yyyyMMddHH", CultureInfo.InvariantCulture);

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
    public async Task<ChannelItemResult> GetChannelItems(InternalChannelItemQuery query, CancellationToken cancellationToken)
    {
        var titles = await _horizon.GetItemsAsync(query.UserId, cancellationToken).ConfigureAwait(false);
        var items = titles.Select(ToChannelItem).ToList();
        return new ChannelItemResult { Items = items, TotalRecordCount = items.Count };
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
