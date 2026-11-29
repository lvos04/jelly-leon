// Uitsluitend testopstelling (S-G1-40, JLT-66). Deze assembly komt nooit in de image of in de geleverde plugin.
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Jellyfin.Plugin.JellyLeon.Belastingproef;

/// <summary>
/// Vervangt in de proefcontainer het standaardvervoer (geen weg naar MediaGuard) door <see cref="BestandVervoer"/>.
/// Werkt in beide volgordes: de plugin registreert haar standaard met TryAdd.
/// </summary>
public sealed class ProefRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.RemoveAll<IMediaGuardVervoer>();
        serviceCollection.AddSingleton<IMediaGuardVervoer, BestandVervoer>();
    }
}

/// <summary>
/// De MediaGuard-simulator van de belastingtest: per route-ID een JSON-antwoord in een alleen-lezen koppeling, dat het
/// harnas tijdens de proef vervangt (bijvoorbeeld "A310-lane bezet"). Ontbreekt het bestand, dan 404: de echte client
/// maakt daar zelf "onbereikbaar" van. De client filtert elk antwoord op zijn eigen witte lijst.
/// </summary>
internal sealed class BestandVervoer : IMediaGuardVervoer
{
    /// <summary>De koppeling in de proefcontainer.</summary>
    internal const string Map = "/jl-belastingproef/mediaguard";

    public bool Beschikbaar => true;

    public async Task<MgAntwoord> VraagAsync(MgRoute route, CancellationToken annulering)
    {
        var pad = Path.Combine(Map, route.Id + ".json");
        if (!File.Exists(pad))
        {
            return new MgAntwoord(404, ReadOnlyMemory<byte>.Empty);
        }

        return new MgAntwoord(200, await File.ReadAllBytesAsync(pad, annulering).ConfigureAwait(false));
    }
}
