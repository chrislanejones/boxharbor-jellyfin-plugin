using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.BoxHarbor.Configuration;

namespace Jellyfin.Plugin.BoxHarbor.Panels;

/// <summary>
/// A BoxHarbor panel shown on the Jellyfin side: one home row in the Roku app.
/// A new panel is a class implementing this and one line in
/// <see cref="ServiceRegistrator"/>; the Roku app asks /BoxHarbor/Panels for
/// the list and draws a row for each, so it needs no change to show it.
/// </summary>
public interface IPanel
{
    /// <summary>Gets the id used in the URL, e.g. "horizon".</summary>
    string Id { get; }

    /// <summary>Gets the row title, e.g. "On the Horizon".</summary>
    string Title { get; }

    /// <summary>Whether the panel is switched on.</summary>
    /// <param name="config">Plugin settings.</param>
    /// <returns>True to list it.</returns>
    bool IsEnabled(PluginConfiguration config);

    /// <summary>The panel's titles for one Jellyfin user.</summary>
    /// <param name="userId">The signed-in user, for library matches.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Titles in row order.</returns>
    Task<IReadOnlyList<PanelItem>> GetItemsAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>A panel as the panel list describes it.</summary>
public sealed class PanelInfo
{
    /// <summary>Gets or sets the id used in the URL.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the row title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets where the row's titles come from, relative to the server.</summary>
    public string ItemsPath { get; set; } = string.Empty;
}

/// <summary>One title in a panel.</summary>
public sealed class PanelItem
{
    /// <summary>Gets or sets a stable id, e.g. "movie-550".</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the TMDb id.</summary>
    public int TmdbId { get; set; }

    /// <summary>Gets or sets "movie" or "tv".</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the year, if known.</summary>
    public string? Year { get; set; }

    /// <summary>Gets or sets the synopsis, if known.</summary>
    public string? Overview { get; set; }

    /// <summary>Gets or sets the portrait poster URL, if any.</summary>
    public string? PosterUrl { get; set; }

    /// <summary>
    /// Gets or sets the Jellyfin item this title already is, when it's in a
    /// library the user can see. The Roku app opens that item on select.
    /// </summary>
    public string? LibraryItemId { get; set; }
}
