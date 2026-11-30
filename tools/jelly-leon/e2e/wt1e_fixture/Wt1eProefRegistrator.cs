using System.Linq;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Controller.SyncPlay;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon;

/// <summary>
/// Alleen de proefbouw: ISyncPlayManager wordt de onversierde upstream-manager, in welke volgorde de registrators ook lopen.
/// Liep de pluginregistratie al, dan valt de decorator weg; liep hij nog niet, dan ziet hij twee registraties en slaat hij over.
/// </summary>
public sealed class Wt1eProefRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        var type = serviceCollection
            .Where(d => d.ServiceType == typeof(ISyncPlayManager))
            .Select(d => d.IsKeyedService ? d.KeyedImplementationType : d.ImplementationType)
            .First(t => t?.FullName == "Emby.Server.Implementations.SyncPlay.SyncPlayManager")!;
        foreach (var fabriek in serviceCollection.Where(d => !d.IsKeyedService && d.ServiceType == typeof(ISyncPlayManager) && d.ImplementationType is null).ToArray())
        {
            serviceCollection.Remove(fabriek);
        }

        serviceCollection.AddSingleton(typeof(ISyncPlayManager), type);
    }
}
