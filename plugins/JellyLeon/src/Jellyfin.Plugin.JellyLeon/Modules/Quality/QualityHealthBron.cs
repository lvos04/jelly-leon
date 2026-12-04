using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Werker;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>
/// De health-checks van de kwaliteitsmodule voor de Hub (B03-058): <c>quality_worker</c>, <c>quality_media_mount</c> en <c>quality_mediaguard</c>,
/// elk met het moment van de meting. Een meting zonder moment of ouder dan <see cref="ConnectorService.MaxAgeSeconds"/> telt in de connector als onbekend,
/// nooit als gezond. Alleen als de module aan staat.
/// </summary>
internal sealed class QualityHealthBron(IModuleSwitches schakelaars, QualityModule module, IMediaMappen media, WerkerBewaker werker, MediaGuardClient mediaGuard, ModuleRegistry modules) : IHealthBron
{
    private static readonly TimeSpan _langePauze = TimeSpan.FromHours(24);

    public IEnumerable<JsonObject> Checks(DateTimeOffset nu)
    {
        if (!schakelaars.IsAan(QualityModule.ModuleSlug))
        {
            yield break;
        }

        var (state, _, mount) = module.Toestand(media.Paden());
        yield return Worker(nu, state);
        yield return mount switch
        {
            MountCheck.Uitkomst.Schrijfbaar => ConnectorService.Check("quality_media_mount", "down", nu, new JsonObject { ["reden"] = "media_mount_writable" }),
            MountCheck.Uitkomst.AlleenLezen => ConnectorService.Check("quality_media_mount", "healthy", nu),
            _ => ConnectorService.Check("quality_media_mount", "unknown", nu, new JsonObject { ["reden"] = "media_mount_unknown" }),
        };
        yield return Hernoem(new MediaGuardHealthBron(mediaGuard, modules).Checks(nu).First(), "quality_mediaguard");
    }

    private JsonObject Worker(DateTimeOffset nu, string moduleToestand)
    {
        var basis = werker.Checks(nu).First();
        var gemeten = DateTimeOffset.Parse(basis["observed_at"]!.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
        if (moduleToestand == "degraded")
        {
            return ConnectorService.Check("quality_worker", "down", nu, new JsonObject { ["reden"] = "opslag_onbeschikbaar" });
        }

        if (werker.Stand == "gepauzeerd" && werker.PauzeBevestigdOp is { } pauze && nu - pauze > _langePauze)
        {
            return ConnectorService.Check("quality_worker", "degraded", gemeten, new JsonObject { ["reden"] = "pauze_langer_dan_24u" });
        }

        return Hernoem(basis, "quality_worker");
    }

    private static JsonObject Hernoem(JsonObject check, string naam)
    {
        var gemeten = DateTimeOffset.Parse(check["observed_at"]!.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
        return ConnectorService.Check(naam, check["status"]!.GetValue<string>(), gemeten, check["detail"]?.DeepClone());
    }
}
