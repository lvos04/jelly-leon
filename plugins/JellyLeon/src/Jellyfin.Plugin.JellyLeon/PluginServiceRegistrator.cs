using System;
using System.Linq;
using Jellyfin.Data.Events.Users;
using Jellyfin.Plugin.JellyLeon.Core;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Hub;
using Jellyfin.Plugin.JellyLeon.Core.Idempotency;
using Jellyfin.Plugin.JellyLeon.Core.Kenmerken;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Privacy;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Core.Werker;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using Jellyfin.Plugin.JellyLeon.Modules.LiveTv;
using Jellyfin.Plugin.JellyLeon.Modules.Metadata;
using Jellyfin.Plugin.JellyLeon.Modules.Quality;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations;
using Jellyfin.Plugin.JellyLeon.Modules.Segments;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Events;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaSegments;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Controller.SyncPlay;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon;

/// <summary>
/// Registreert Core en de modules van de ene Jelly Leon-plugin (ADR-0016). Core bestaat één keer; elke module krijgt
/// dezelfde Core-diensten, zodat er geen gedeelde dienst is die per module verschilt.
/// </summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.TryAddSingleton(TimeProvider.System);
        serviceCollection.AddSingleton(sp =>
        {
            var paden = sp.GetRequiredService<IApplicationPaths>();
            return new PluginOpslag(paden.DataPath, paden.CachePath, sp.GetRequiredService<ILogger<PluginOpslag>>());
        });
        serviceCollection.AddSingleton(sp => sp.GetRequiredService<PluginOpslag>().Paden);
        serviceCollection.AddSingleton<CoreDatabase>();
        serviceCollection.AddSingleton<SecretStore>();
        serviceCollection.AddSingleton<IHealthBron>(sp => sp.GetRequiredService<SecretStore>());
        serviceCollection.AddHostedService<OpslagDienst<SecretStore>>();
        serviceCollection.AddSingleton<InternalWriteScope>();
        serviceCollection.AddSingleton<HubPin>();
        serviceCollection.AddSingleton<JtiStore>();
        serviceCollection.AddSingleton<IdempotencyStore>();
        serviceCollection.AddSingleton<Outbox>();
        serviceCollection.AddSingleton<PluginModuleSwitches>();
        serviceCollection.AddSingleton<IModuleSwitches>(sp => sp.GetRequiredService<PluginModuleSwitches>());

        // Modules: elk met een eigen schakelaar, eigen SQLite-bestand en eigen routes.
        serviceCollection.AddSingleton<DevicesModule>();
        serviceCollection.AddSingleton<IJellyLeonModule>(sp => sp.GetRequiredService<DevicesModule>());
        // F5-S3 (B03-062): de GPU-assistent; de servervelden (configuratie, XML, paden) komen pas bij het eerste verzoek.
        serviceCollection.AddSingleton<EncodingAssistantApplier>();
        serviceCollection.AddSingleton<GpuAssistent>();
        serviceCollection.AddSingleton<IKwaliteitBron, KwaliteitBron>();
        serviceCollection.AddSingleton(sp => new QualityModule(
            sp.GetRequiredService<JlPaths>(), sp.GetRequiredService<SecretStore>(), sp.GetRequiredService<Outbox>(), sp.GetRequiredService<IMediaMappen>())
        {
            Bibliotheek = sp.GetRequiredService<IKwaliteitBron>(),
        });
        serviceCollection.AddSingleton<IJellyLeonModule>(sp => sp.GetRequiredService<QualityModule>());
        serviceCollection.AddSingleton<IHealthBron, QualityHealthBron>();
        serviceCollection.AddSingleton<QualityDienst>();
        serviceCollection.AddHostedService<OpslagDienst<QualityDienst>>();
        serviceCollection.AddSingleton<ILibraryPostScanTask, KwaliteitNaScan>();
        serviceCollection.AddSingleton<RecommendationsModule>();
        serviceCollection.AddSingleton<IJellyLeonModule>(sp => sp.GetRequiredService<RecommendationsModule>());
        serviceCollection.AddSingleton<ProviderOrderService>();
        serviceCollection.AddSingleton<AanbevelingsOnderhoud>();
        serviceCollection.AddHostedService<OpslagDienst<AanbevelingsOnderhoud>>();
        serviceCollection.AddSingleton<Func<Configuration.AnimeOptions>>(sp => sp.GetRequiredService<PluginModuleSwitches>().AnimeInstellingen);
        serviceCollection.AddSingleton<Func<Configuration.HouseholdOptions>>(sp => sp.GetRequiredService<PluginModuleSwitches>().HuishoudInstellingen);
        serviceCollection.AddSingleton<Func<Configuration.EvaluationOptions>>(sp => sp.GetRequiredService<PluginModuleSwitches>().EvaluatieInstellingen);
        serviceCollection.AddSingleton<AanbevelingsProfielen>();
        serviceCollection.AddSingleton<Func<AanbevelingsProfielen?>>(sp => () =>
            sp.GetRequiredService<PluginOpslag>().Beschikbaar ? sp.GetRequiredService<AanbevelingsProfielen>() : null);
        serviceCollection.AddSingleton<AanbevelingsBibliotheek>();
        serviceCollection.TryAddSingleton<LeesSimilarMetadata>(sp => sp.GetRequiredService<AanbevelingsBibliotheek>().Similar);
        serviceCollection.AddSingleton<SegmentsModule>();
        serviceCollection.AddSingleton<IJellyLeonModule>(sp => sp.GetRequiredService<SegmentsModule>());
        serviceCollection.AddSingleton<IMediaSegmentProvider, SegmentProvider>();
        serviceCollection.AddSingleton<SegmentBibliotheek>();
        serviceCollection.AddSingleton<SegmentPublicatie>();
        serviceCollection.AddSingleton<LiveTvModule>();
        serviceCollection.AddSingleton<IJellyLeonModule>(sp => sp.GetRequiredService<LiveTvModule>());
        serviceCollection.TryAddSingleton<IOpnameUitvoerder, OnbekendeUitvoerder>();
        serviceCollection.AddSingleton<OpnamePlanner>();
        serviceCollection.AddHostedService<OpslagDienst<OpnamePlanner>>();
        serviceCollection.AddSingleton<MetadataModule>();
        serviceCollection.AddSingleton<IJellyLeonModule>(sp => sp.GetRequiredService<MetadataModule>());
        serviceCollection.AddSingleton<MetadataBibliotheek>();
        serviceCollection.AddSingleton<MetadataScan>();
        serviceCollection.AddHostedService<OpslagDienst<MetadataScan>>();
        serviceCollection.AddSingleton<SubtitlesModule>();
        serviceCollection.AddSingleton<IJellyLeonModule>(sp => sp.GetRequiredService<SubtitlesModule>());
        serviceCollection.AddSingleton<OndertitelInventaris>();
        // S-P5-100/102 (ADR-0053): de ene vervoerder naar model-apps en de mt-client; zonder instelling staat vertalen uit.
        serviceCollection.TryAddSingleton<Core.ModelApps.IModelAppVervoer, Core.ModelApps.ModelAppVervoer>();
        serviceCollection.AddSingleton<MtVertaalClient>();
        serviceCollection.TryAddSingleton<IMtVertaalClient>(sp => sp.GetRequiredService<MtVertaalClient>());
        serviceCollection.AddSingleton<MotorStandCache>();
        serviceCollection.AddSingleton<IHealthBron, SubtitlesHealthBron>();
        serviceCollection.AddSingleton<IPublicatieServer, JellyfinPublicatieServer>();
        serviceCollection.AddSingleton<PublicatieDienst>();
        serviceCollection.AddHostedService<OpslagDienst<PublicatieDienst>>();
        serviceCollection.AddSingleton<IVertaalDepublicatie>(sp => sp.GetRequiredService<PublicatieDienst>());
        // B03-008 (S-G4-49, ADR-0052): scèneindex van de ondertiteltekst; bouw alleen als de planner licht werk toelaat.
        serviceCollection.AddSingleton<SceneZoeker>();
        serviceCollection.AddHostedService<OpslagDienst<SceneZoeker>>();
        serviceCollection.AddSingleton(sp => new WatchTogetherModule(sp.GetRequiredService<JlPaths>(), sp.GetRequiredService<SecretStore>(),
            sp.GetRequiredService<Outbox>(), sp.GetRequiredService<IModuleSwitches>())
        {
            Live = () => sp.GetRequiredService<WatchBewaking>().Lees(),
        });
        serviceCollection.AddSingleton<IJellyLeonModule>(sp => sp.GetRequiredService<WatchTogetherModule>());
        RegistreerWatchTogether(serviceCollection);

        serviceCollection.AddSingleton<SegmentDienst>();
        serviceCollection.AddSingleton<IHealthBron, SegmentHealthBron>();
        serviceCollection.AddHostedService<OpslagDienst<SegmentDienst>>();
        serviceCollection.AddSingleton<ModuleRegistry>();

        serviceCollection.AddSingleton<PrivacyService>();
        serviceCollection.AddSingleton<KidPolicy>();
        serviceCollection.AddSingleton<ISessionAuthenticator>(sp => new JellyfinSessionAuthenticator(
            sp.GetRequiredService<IAuthService>(),
            sp.GetRequiredService<PluginOpslag>().Beschikbaar ? sp.GetRequiredService<KidPolicy>() : null));
        serviceCollection.AddSingleton<JlPipeline>();
        serviceCollection.AddSingleton<IMediaMappen, BibliotheekMappen>();
        serviceCollection.AddSingleton<ConnectorService>();
        serviceCollection.AddScoped<IEventConsumer<UserDeletedEventArgs>>(sp => new UserDeletedConsumer(
            sp.GetRequiredService<PluginOpslag>().Beschikbaar ? sp.GetRequiredService<PrivacyService> : null,
            sp.GetRequiredService<ILogger<UserDeletedConsumer>>()));
        serviceCollection.AddSingleton<DevicesListener>();
        serviceCollection.AddHostedService<OpslagDienst<DevicesListener>>();
        // De laneplanner (S-G4-03) en de socketdienst van de lanewrapper (B03-063, ADR-0049); de socket start alleen met een
        // veilige /run/jelly-leon. Zonder bevestigde nodes, needs of met Devices uit kiest de planner niets (upstreamgedrag).
        serviceCollection.AddSingleton(sp =>
        {
            // De sessiebron lui: bij een onveilige opslag abonneert de host zich niet op de sessies (OpslagTerugvalTests).
            return new LanePlanner(
                () => sp.GetRequiredService<GpuAssistent>().Lanekandidaten(),
                () => sp.GetRequiredService<MediaGuardClient>().Beeld,
                () => sp.GetRequiredService<IModuleSwitches>().IsAan(DevicesModule.ModuleSlug),
                () => sp.GetRequiredService<DevicesLiveBron>().LopendeSleutels(),
                sleutel => sp.GetRequiredService<DevicesLiveBron>().DvProfiel(sleutel),
                // Lui: de outbox hangt aan de opslag; bij onveilige opslag moet de host toch starten (Devices staat dan uit).
                () => sp.GetRequiredService<Outbox>(),
                sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<LanePlanner>>())
            {
                // Lui om dezelfde reden als de outbox: de G7-stand komt alleen met Devices aan (veilige opslag).
                Budget = () => sp.GetRequiredService<BudgetBeslisser>(),
            };
        });
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<LanePlanner>());
        serviceCollection.AddHostedService<LaneSocket>();

        // De ene MediaGuard-viewerclient (B03-009, ADR-0034). Standaard is er geen weg naar MediaGuard: status onbekend.
        serviceCollection.TryAddSingleton<IMediaGuardVervoer, GeenMediaGuardVervoer>();
        serviceCollection.TryAddSingleton<IMgKandidaten, GeenMgKandidaten>();
        serviceCollection.AddSingleton<MediaGuardClient>();
        serviceCollection.AddSingleton<IHealthBron, MediaGuardHealthBron>();
        serviceCollection.AddSingleton(sp => new MediaGuardPoller(
            sp.GetRequiredService<MediaGuardClient>(), sp.GetRequiredService<TimeProvider>(),
            () => sp.GetRequiredService<IModuleSwitches>().IsAan(SubtitlesModule.ModuleSlug)));
        serviceCollection.AddHostedService<OpslagDienst<MediaGuardPoller>>();

        // De ene planner en de ene budgetbeslisser (B03-018, ADR-0035). De werkerbewaker (ADR-0038) start de werker alleen
        // als een actieve module jobtypes heeft en /run/jelly-leon veilig is; anders draait er geen zwaar werk.
        serviceCollection.AddSingleton<WerkerBewaker>();
        serviceCollection.TryAddSingleton<IWerker>(sp => sp.GetRequiredService<WerkerBewaker>());
        serviceCollection.AddSingleton<IHealthBron>(sp => sp.GetRequiredService<WerkerBewaker>());
        serviceCollection.AddHostedService<OpslagDienst<WerkerBewaker>>();
        // De featurecache van de bestandspas (S-G1-34): modules vragen kenmerken op, de ene wachtrij van de planner (S-G1-36) neemt ze aan.
        serviceCollection.AddSingleton<BatchWachtrij>();
        serviceCollection.AddSingleton<IBestandspasAanvragen>(sp => sp.GetRequiredService<BatchWachtrij>());
        serviceCollection.AddSingleton<Bestandskenmerken>();
        serviceCollection.TryAddSingleton<IOvernameProces>(sp => new OvernameProces(sp.GetRequiredService<JlPaths>().OvernameDir));
        serviceCollection.AddSingleton<Core.Overname.OvernameDienst>();
        serviceCollection.AddSingleton<ISessieBron, ServerSessies>();
        serviceCollection.AddSingleton<LeesfoutBreker>();
        serviceCollection.AddSingleton<DevicesLiveBron>();
        serviceCollection.AddSingleton<ILiveBron>(sp => sp.GetRequiredService<DevicesLiveBron>());
        serviceCollection.AddSingleton(sp => new BudgetBeslisser(sp.GetRequiredService<ILiveBron>(), sp.GetRequiredService<Outbox>()));
        serviceCollection.AddSingleton<IHealthBron, BudgetHealthBron>();
        serviceCollection.AddSingleton<ClientLogRapporten>();
        serviceCollection.AddSingleton<IHealthBron>(sp => sp.GetRequiredService<ClientLogRapporten>());
        serviceCollection.AddSingleton<BatchPlanner>();
        serviceCollection.AddHostedService<OpslagDienst<BatchPlanner>>();

        // B03-010 (ADR-0042): inlog op de statische stream- en ondertitelroutes; standaard uit, zelftest altijd beschikbaar.
        StreamInlogRegistratie.Registreer(serviceCollection, Environment.GetEnvironmentVariable);

        // B03-068 (ADR-0050): de serverzijdige correctie voor stock-clients. Altijd in de pijplijn, maar zonder opt-in van een
        // beheerder (server_correction) wijzigt het filter niets.
        ServerCorrectieRegistratie.Registreer(serviceCollection);

        // Spike (ADR-0033): 1 MiB vóór routing en authenticatie; standaard uit, de controle per route blijft altijd staan.
        if (JlStartupFilterSpike.IsAan(Environment.GetEnvironmentVariable))
        {
            serviceCollection.AddTransient<IStartupFilter, JlStartupFilterSpike>();
        }
    }

    private static void RegistreerWatchTogether(IServiceCollection diensten)
    {
        var registraties = diensten.Where(d => !d.IsKeyedService && d.ServiceType == typeof(ISyncPlayManager)).ToArray();
        if (registraties is [var origineel] && origineel.Lifetime == ServiceLifetime.Singleton
            && origineel.ImplementationType is { FullName: "Emby.Server.Implementations.SyncPlay.SyncPlayManager" } type)
        {
            // DI houdt de oorspronkelijke singleton en zijn Dispose in eigendom. Geen tweede SyncPlayManager.
            diensten.Remove(origineel);
            diensten.AddKeyedSingleton(typeof(ISyncPlayManager), typeof(WatchDecorator), type);
            diensten.AddSingleton<Func<WatchTogetherModule>>(sp => sp.GetRequiredService<WatchTogetherModule>);
            diensten.AddSingleton<ISyncPlayManager>(sp => new WatchDecorator(
                sp.GetRequiredKeyedService<ISyncPlayManager>(typeof(WatchDecorator)),
                sp.GetRequiredService<MediaBrowser.Controller.Session.ISessionManager>(), sp.GetRequiredService<IModuleSwitches>(),
                sp.GetRequiredService<Func<WatchTogetherModule>>(), sp.GetRequiredService<WatchHuishouden>(), sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<WatchDecorator>>()));
        }

        diensten.AddSingleton<WatchHuishouden>();
        diensten.AddSingleton<InviteNotifier>();
        diensten.AddSingleton(WatchToelating.Maak);
        diensten.AddHostedService(sp => sp.GetRequiredService<WatchToelating>());
        diensten.AddSingleton<FollowController>(sp =>
        {
            var volg = new FollowController(sp.GetRequiredService<MediaBrowser.Controller.Session.ISessionManager>(), sp.GetRequiredService<TimeProvider>(),
                sp.GetRequiredService<ILogger<FollowController>>());
            if (sp.GetService<MediaBrowser.Controller.SyncPlay.ISyncPlayManager>() is WatchDecorator decorator)
            {
                volg.Koppel(decorator);
            }

            return volg;
        });

        diensten.AddSingleton<Func<ISyncPlayManager?>>(sp => sp.GetService<ISyncPlayManager>);
        diensten.AddSingleton<WatchBewaking>();
        diensten.AddSingleton<IHealthBron>(sp => sp.GetRequiredService<WatchBewaking>());
        diensten.AddHostedService<OpslagDienst<WatchBewaking>>();
    }
}
