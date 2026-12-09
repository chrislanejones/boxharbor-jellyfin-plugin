using System;
using System.Collections.Generic;
using System.Globalization;
using Jellyfin.Plugin.BoxHarbor.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.BoxHarbor;

/// <summary>
/// BoxHarbor for Jellyfin: On the Horizon as a channel in every Jellyfin app,
/// and BoxHarbor's panels as home rows on the BoxHarbor build of the Roku app.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>Initializes a new instance of the <see cref="Plugin"/> class.</summary>
    /// <param name="applicationPaths">Server paths.</param>
    /// <param name="xmlSerializer">Config serializer.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>Gets the running instance.</summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "BoxHarbor";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("411facd0-54e8-424b-b10b-64cff7d776f7");

    /// <inheritdoc />
    public override string Description => "BoxHarbor's On the Horizon in every Jellyfin app, with Get it with BoxHarbor for admins.";

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages()
    {
        return new[]
        {
            new PluginPageInfo
            {
                Name = Name,
                EmbeddedResourcePath = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}.Configuration.configPage.html",
                    GetType().Namespace),
            },
        };
    }
}
