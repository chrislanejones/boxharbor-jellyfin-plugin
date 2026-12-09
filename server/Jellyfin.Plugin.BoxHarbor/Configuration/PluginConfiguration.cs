using Jellyfin.Plugin.BoxHarbor.Horizon;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.BoxHarbor.Configuration;

/// <summary>
/// The plugin's settings. Defaults follow the rules BoxHarbor runs with on the
/// Dell (TMDb ranking, titles still in cinemas left out, anime hidden) with
/// Asian titles switched off too.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets where BoxHarbor answers: its On the Horizon filters (Hidden
    /// genres), Get it with BoxHarbor and Choose a release all go there. On the
    /// Dell Jellyfin shares BoxHarbor's network, hence 127.0.0.1. Empty uses
    /// only the filters below, and Get it does nothing.
    /// </summary>
    public string BoxHarborUrl { get; set; } = "http://127.0.0.1:3000";

    /// <summary>
    /// Signs Get it with BoxHarbor links (made on first use). Not shown on the
    /// dashboard page; clearing it makes a new one and retires old links.
    /// </summary>
    public string GetItSecret { get; set; } = string.Empty;

    /// <summary>Gets or sets the TMDb key: a v4 read token (starts "eyJ") or a v3 API key.</summary>
    public string TmdbToken { get; set; } = string.Empty;

    /// <summary>Gets or sets the region whose cinema slate counts as "in theatres".</summary>
    public string Region { get; set; } = "US";

    /// <summary>Gets or sets a value indicating whether the On the Horizon panel is on.</summary>
    public bool HorizonEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether films still in cinemas are left
    /// out. BoxHarbor's Streaming default: their only copies are CAM rips.
    /// </summary>
    public bool HideInTheatres { get; set; } = true;

    /// <summary>
    /// Gets or sets the TMDb genre ids and made-up tags (anime -1, overseas
    /// -2 and down) On the Horizon leaves out. An array, not a list: the XML
    /// serializer replaces an array but appends to a list's defaults.
    /// </summary>
    public int[] HiddenTags { get; set; } = Tags.DefaultHidden;

    /// <summary>Gets or sets how many titles the row shows.</summary>
    public int RowLength { get; set; } = 40;

    /// <summary>Gets or sets the most films, and most series, in the On the Horizon channel's folders.</summary>
    public int ChannelPerKind { get; set; } = 100;

    /// <summary>
    /// Gets or sets a value indicating whether panels are served only to the
    /// Jellyfin Roku app. On for now: Roku is the only client that shows them.
    /// </summary>
    public bool RokuOnly { get; set; } = true;
}
