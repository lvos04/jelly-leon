using System;
using System.Collections.Concurrent;
using System.Reflection;
using Emby.Server.Implementations.SyncPlay;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace Jellyfin.Plugin.JellyLeon.Tests.Wt1b;

/// <summary>WT-1b: bouwt de manager zoals de server: upstream-registratie, daarna de pluginregistratie, module watch aan.</summary>
internal static class WatchUpstreamHarnas
{
    private static readonly ConcurrentBag<IDisposable> _open = new();

    static WatchUpstreamHarnas() => AppDomain.CurrentDomain.ProcessExit += (_, _) =>
    {
        while (_open.TryTake(out var d))
        {
            d.Dispose();
        }
    };

    public static ISyncPlayManager Maak(IUserManager gebruikers, ISessionManager sessies, ILibraryManager bibliotheek, long? wachttijd)
    {
        var h = new Harnas();
        h.Schakelaars.Zet(WatchTogetherModule.ModuleSlug, true);
        var diensten = new ServiceCollection();
        diensten.AddLogging();
        diensten.AddSingleton(gebruikers);
        diensten.AddSingleton(sessies);
        diensten.AddSingleton(bibliotheek);
        diensten.AddSingleton<ISyncPlayManager, SyncPlayManager>();
        new PluginServiceRegistrator().RegisterServices(diensten, Mock.Of<IServerApplicationHost>());
        diensten.AddSingleton<IModuleSwitches>(h.Schakelaars);
        diensten.AddSingleton(h.Dienst<WatchTogetherModule>());
        var provider = diensten.BuildServiceProvider();
        _open.Add(provider);
        _open.Add(h);
        var manager = provider.GetRequiredService<ISyncPlayManager>();
        if (manager is not WatchDecorator || !h.Schakelaars.IsAan(WatchTogetherModule.ModuleSlug))
        {
            throw new InvalidOperationException("WT-1b: de decorator is niet actief");
        }

        if (wachttijd is long ms)
        {
            // GroupWaitTimeout is internal (alleen zichtbaar voor de upstream-testassembly); de waarde zet upstream ook zo.
            typeof(SyncPlayManager).GetProperty("GroupWaitTimeout", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(provider.GetRequiredKeyedService<ISyncPlayManager>(typeof(WatchDecorator)), ms);
        }
        return manager;
    }
}
