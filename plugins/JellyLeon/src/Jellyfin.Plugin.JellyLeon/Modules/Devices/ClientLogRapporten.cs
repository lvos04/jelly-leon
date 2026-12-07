using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using MediaBrowser.Controller.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// B03-069 (stock Android TV): het <c>media_capabilities_report</c> dat de officiële app via de bestaande knop
/// (<c>POST /ClientLog/Document</c>) als <c>upload_*.log</c> in de logmap van de server zet. Alleen lezen en alleen binnen het
/// opruimvenster (<c>LogFileRetentionDays</c>): een ouder bestand wordt niet geopend. De lezer schrijft, verplaatst of wist niets
/// in de logmap en neemt niets uit het rapport over (geen apparaatgegevens); hij telt alleen of er een rapport is.
/// </summary>
internal sealed class ClientLogRapporten(IServiceProvider diensten, IModuleSwitches schakelaars) : IHealthBron
{
    public const string CheckNaam = "clientlog.reports";
    public const string NietBeschikbaar = "rapport niet beschikbaar";
    private const int MaxBestanden = 50;
    private const int KopBytes = 4096;

    /// <summary>De stand voor de apparaatpagina en de health-check; <c>unavailable</c> als upload uit staat of er geen rapport te lezen is.</summary>
    public JsonObject Stand(DateTimeOffset nu)
    {
        var config = diensten.GetService<IServerConfigurationManager>();
        int? aantal = null;
        string? reden;
        var state = "unavailable";
        var tv = false;
        var opslagFout = false;
        try
        {
            tv = diensten.GetService<DevicesModule>()?.HeeftStockAndroidTv() == true;
        }
        catch (JlException)
        {
            opslagFout = true;
        }

        if (opslagFout)
        {
            reden = "opslag_onbeschikbaar";
        }
        else if (!tv)
        {
            // Geen stock Android TV bekend: er is geen rapport te verwachten, dus geen storing.
            state = "not_applicable";
            reden = "geen_android_tv";
        }
        else if (config?.Configuration is null)
        {
            reden = "instellingen_onbekend";
        }
        else if (!config.Configuration.AllowClientLogUpload)
        {
            reden = "upload_uit";
        }
        else
        {
            aantal = Tel(config.CommonApplicationPaths?.LogDirectoryPath, nu.UtcDateTime.AddDays(-Math.Clamp(config.Configuration.LogFileRetentionDays, 0, 3650)));
            reden = aantal switch { null => "logmap_onleesbaar", 0 => "geen_rapport_in_venster", _ => null };
        }

        return new JsonObject
        {
            ["state"] = reden is null ? "ok" : state,
            ["reason"] = reden,
            ["reports"] = aantal ?? 0,
            ["message"] = reden is null ? null : NietBeschikbaar,
        };
    }

    public IEnumerable<JsonObject> Checks(DateTimeOffset nu)
    {
        if (!schakelaars.IsAan(DevicesModule.ModuleSlug))
        {
            yield break;
        }

        var stand = Stand(nu);
        // Contract §6 kent geen "unavailable". Een ontbrekend handmatig rapport (of geen Android TV) is geen storing en houdt de Hub-totaalstand gezond
        // (anders een blijvend vals incident); een uitgeschakelde upload of onleesbare instellingen/logmap is unknown, nooit healthy.
        var gezond = (string?)stand["state"] is "ok" or "not_applicable" || (string?)stand["reason"] == "geen_rapport_in_venster";
        yield return ConnectorService.Check(CheckNaam, gezond ? "healthy" : "unknown", nu, stand);
    }

    /// <summary>Aantal leesbare rapporten binnen het venster; null als de logmap zelf niet te lezen is.</summary>
    internal static int? Tel(string? map, DateTime grensUtc)
    {
        if (string.IsNullOrEmpty(map) || !Directory.Exists(map))
        {
            return null;
        }

        try
        {
            return new DirectoryInfo(map).EnumerateFiles("upload_*.log", SearchOption.TopDirectoryOnly)
                .Where(f => f.LinkTarget is null && f.LastWriteTimeUtc >= grensUtc) // buiten het venster of een koppeling: niet openen
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .Take(MaxBestanden)
                .Count(IsRapport);
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Alleen de YAML-kop: "---", dan "type: media_capabilities_report" vóór de afsluitende "---" (deviceProfileReport.kt).
    private static bool IsRapport(FileInfo bestand)
    {
        try
        {
            using var stroom = bestand.OpenRead();
            var buffer = new byte[KopBytes];
            var gelezen = stroom.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            var regels = Encoding.UTF8.GetString(buffer, 0, gelezen).Split('\n').Select(r => r.TrimEnd('\r')).ToList();
            if (regels.Count == 0 || regels[0] != "---")
            {
                return false;
            }

            foreach (var regel in regels.Skip(1))
            {
                if (regel == "---")
                {
                    return false;
                }

                if (regel == "type: media_capabilities_report")
                {
                    return true;
                }
            }

            return false;
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
