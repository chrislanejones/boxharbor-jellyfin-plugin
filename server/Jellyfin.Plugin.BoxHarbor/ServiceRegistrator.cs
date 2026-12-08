using Jellyfin.Plugin.BoxHarbor.Horizon;
using Jellyfin.Plugin.BoxHarbor.Panels;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Channels;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.BoxHarbor;

/// <summary>Registers the plugin's services with Jellyfin.</summary>
public class ServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<TmdbClient>();
        serviceCollection.AddSingleton<BoxHarborFilters>();
        serviceCollection.AddSingleton<BoxHarborReleases>();

        // Panels, in the order their rows appear. Add the next one here.
        serviceCollection.AddSingleton<IPanel, HorizonPanel>();

        // On the Horizon as a channel, for every Jellyfin app. Jellyfin 12
        // only loads the channels a plugin registers here.
        serviceCollection.AddSingleton<IChannel, HorizonChannel>();
    }
}
