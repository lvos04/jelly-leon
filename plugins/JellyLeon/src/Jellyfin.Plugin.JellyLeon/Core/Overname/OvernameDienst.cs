using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Core.Werker;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Core.Overname;

/// <summary>
/// De overname-assistent (ADR-0036): bewaart instellingen, sleutels en akkoorden, bepaalt welke stap mag en start de
/// bestaande overnametool via <see cref="IOvernameProces"/>. Eén run tegelijk; een start loopt op de achtergrond en het
/// scherm leest de stand terug. Sleutelwaarden staan alleen in de geheimenmap; de tool krijgt uitsluitend de bestandspaden.
/// </summary>
internal sealed partial class OvernameDienst : IDisposable
{
    public const string EmbySleutel = "overname-emby-api-key";
    public const string JlSleutel = "overname-jelly-leon-api-key";
    public const string AkkoordSchema = "jelly-leon/emby-overname-akkoord/1";

    private static readonly TimeSpan _lang = TimeSpan.FromHours(12);
    private static readonly TimeSpan _kort = TimeSpan.FromMinutes(5);
    private static readonly JsonSerializerOptions _json = new() { WriteIndented = true };

    private readonly string _werkmap;
    private readonly SecretStore _geheimen;
    private readonly InternalWriteScope _bestanden;
    private readonly IOvernameProces _proces;
    private readonly TimeProvider _klok;
    private readonly ILogger<OvernameDienst> _log;
    private readonly SemaphoreSlim _slot = new(1, 1);
    private readonly object _stand = new();
    private JsonObject? _bezig;

    public OvernameDienst(JlPaths paden, SecretStore geheimen, InternalWriteScope bestanden, IOvernameProces proces, TimeProvider klok, ILogger<OvernameDienst> log)
    {
        _werkmap = paden.OvernameDir;
        _geheimen = geheimen;
        _bestanden = bestanden;
        _proces = proces;
        _klok = klok;
        _log = log;
    }

    /// <summary>Gets de lopende achtergrondrun (voor tests en een nette afsluiting); voltooid als er niets loopt.</summary>
    public Task Lopend { get; private set; } = Task.CompletedTask;

    private string Runs => Path.Combine(_werkmap, "runs");

    private string Assistent => Path.Combine(_werkmap, "assistent.json");

    public JsonObject Stand()
    {
        var bestand = LeesAssistent();
        var laatste = bestand["laatste"] as JsonObject;
        // Blijvend: na exitcode 9 blijven overzetten en delta dicht, ook na andere stappen, tot een nieuwe proefrun slaagt.
        var gestopt = (bool?)bestand["doel_gestopt"] == true || (int?)laatste?["exitcode"] == 9;
        var runs = new JsonArray();
        string? overzetbaar = null;
        var overzet = false;
        bool? overstap = null;
        // shortcut: leest de rapporten van de laatste 20 runs bij elke stand; bij grote bibliotheken een index bijhouden.
        foreach (var id in RunIds().Take(20))
        {
            var soort = id[(id.LastIndexOf('-') + 1)..];
            var rapport = LeesJson(Path.Combine(Runs, id, soort == "inventaris" ? "inventaris.json" : "rapport.json"));
            var akkoord = rapport is null ? null : LeesJson(Path.Combine(Runs, id, "akkoord.json"));
            var volledig = rapport is not null && akkoord is not null && AkkoordKlopt(rapport, akkoord, soort == "proefrun" ? "plan" : "cutover");
            var controle = LeesJson(Path.Combine(Runs, id, "controle.json"));
            var toegestaan = (bool?)controle?["overstap_toegestaan"] == true;
            if (soort == "proefrun" && rapport is not null && overzetbaar is null && !overzet)
            {
                // Alleen de nieuwste proefrun, en alleen als er sindsdien niet is overgezet.
                overzetbaar = volledig && !gestopt ? id : string.Empty;
            }

            if (soort == "overzetting" && rapport is not null)
            {
                overstap ??= toegestaan;
                overzet = true;
            }

            runs.Add(new JsonObject
            {
                ["id"] = id,
                ["soort"] = soort,
                ["rapport"] = rapport is not null,
                ["akkoord"] = volledig,
                ["overstap_toegestaan"] = toegestaan,
            });
        }

        var instellingen = bestand["instellingen"]?.DeepClone() as JsonObject ?? LegeInstellingen();
        JsonObject? bezig;
        lock (_stand)
        {
            bezig = _bezig?.DeepClone().AsObject();
        }

        return new JsonObject
        {
            ["instellingen"] = instellingen,
            ["sleutels"] = new JsonObject { ["emby"] = Ingesteld(EmbySleutel), ["jelly_leon"] = Ingesteld(JlSleutel) },
            ["bezig"] = bezig,
            ["laatste"] = laatste?.DeepClone(),
            ["doel_gestopt"] = gestopt,
            ["runs"] = runs,
            ["mag"] = new JsonObject
            {
                ["overzetten"] = string.IsNullOrEmpty(overzetbaar) ? null : overzetbaar,
                ["delta"] = overzet && !gestopt,
            },
            ["overstap_toegestaan"] = overstap == true,
        };
    }

    public JsonObject ZetInstellingen(string embyUrl, IReadOnlyList<string> paden, IReadOnlyList<string> gebruikers)
    {
        var bestand = LeesAssistent();
        bestand["instellingen"] = new JsonObject
        {
            ["emby_url"] = embyUrl,
            ["paden"] = new JsonArray(paden.Select(p => (JsonNode)p).ToArray()),
            ["gebruikers"] = new JsonArray(gebruikers.Select(g => (JsonNode)g).ToArray()),
        };
        SchrijfAssistent(bestand);
        return Stand();
    }

    public JsonObject ZetSleutels(string? emby, string? jellyLeon)
    {
        if (emby is not null)
        {
            _geheimen.Schrijf(EmbySleutel, Encoding.UTF8.GetBytes(emby));
        }

        if (jellyLeon is not null)
        {
            _geheimen.Schrijf(JlSleutel, Encoding.UTF8.GetBytes(jellyLeon));
        }

        _log.LogInformation("Jelly Leon: overname-sleutels bijgewerkt (Emby {Emby}, Jelly Leon {Jl}).", emby is not null, jellyLeon is not null);
        return Stand();
    }

    /// <summary>Start inventaris, proefrun, delta of overzetten op de achtergrond; gooit 409 als dat nu niet mag.</summary>
    public JsonObject Start(string stap, string jlUrl, string? run = null)
    {
        run = run is null ? null : Canoniek(run);
        if (!_slot.Wait(0))
        {
            throw Fouten.Conflict("overname_bezig");
        }

        try
        {
            // Binnen het slot: een run die net eindigde telt mee in de controles.
            var stand = Stand();
            if (stap is "delta" or "overzetten" && stand["doel_gestopt"]!.GetValue<bool>())
            {
                throw Fouten.Conflict("doel_niet_bevestigd");
            }

            if (stap == "delta" && stand["mag"]!["delta"]!.GetValue<bool>() is false)
            {
                throw Fouten.Conflict("geen_overzetting");
            }

            if (stap == "overzetten" && (run is null || (string?)stand["mag"]!["overzetten"] != run))
            {
                throw Fouten.Conflict("akkoord_onvolledig");
            }

            _bestanden.MaakMap(_werkmap);
            lock (_stand)
            {
                _bezig = new JsonObject { ["stap"] = stap, ["gestart"] = _klok.GetUtcNow().ToString("O", CultureInfo.InvariantCulture) };
            }

            var argumenten = stap == "inventaris" ? null : Basis(stap == "overzetten" ? "overzetten" : "proefrun", jlUrl, run);
            Lopend = Task.Run(() => VoerUitAsync(stap, argumenten));
        }
        catch
        {
            lock (_stand)
            {
                _bezig = null;
            }

            _slot.Release();
            throw;
        }

        return Stand();
    }

    public JsonObject Run(string id)
    {
        id = Canoniek(id);
        var (soort, rapport) = LeesRun(id);
        var akkoord = LeesJson(Path.Combine(Runs, id, "akkoord.json"));
        return new JsonObject
        {
            ["id"] = id,
            ["soort"] = soort,
            ["rapport"] = rapport,
            ["akkoord"] = akkoord,
            ["akkoord_volledig"] = akkoord is not null && soort != "inventaris" && AkkoordKlopt(rapport, akkoord, soort == "proefrun" ? "plan" : "cutover"),
            ["controle"] = LeesJson(Path.Combine(Runs, id, "controle.json")),
        };
    }

    /// <summary>Slaat het akkoord op elk verschil op; bij een eindrapport bevestigt de tool het met akkoord-controle.</summary>
    public async Task<JsonObject> GeefAkkoordAsync(string id, IReadOnlyCollection<string> verschillen, string door)
    {
        id = Canoniek(id);
        var (soort, rapport) = LeesRun(id);
        if (soort == "inventaris")
        {
            throw Fouten.Conflict("geen_akkoord_nodig");
        }

        var vereist = Verschillen(rapport);
        var gegeven = verschillen.ToHashSet(StringComparer.Ordinal);
        var onbekend = gegeven.Except(vereist).Take(20).Select(v => ("verschillen", "onbekend_verschil", "Dit verschil hoort niet bij dit rapport: " + v));
        var open = vereist.Except(gegeven).Take(20).Select(v => ("verschillen", "akkoord_onvolledig", "Bevestig ook verschil " + v + "."));
        var fouten = onbekend.Concat(open).ToArray();
        if (fouten.Length > 0)
        {
            throw Fouten.Validatie(fouten);
        }

        if (!await _slot.WaitAsync(0).ConfigureAwait(false))
        {
            throw Fouten.Conflict("overname_bezig");
        }

        try
        {
            var akkoordSoort = soort == "proefrun" ? "plan" : "cutover";
            var akkoord = new JsonObject
            {
                ["schema"] = AkkoordSchema,
                ["soort"] = akkoordSoort,
                ["rapport_inhoud_sha256"] = (string?)rapport["inhoud_sha256"],
                ["plan_sha256"] = (string?)rapport["plan_sha256"],
                ["akkoord_door"] = door,
                ["datum"] = _klok.GetUtcNow().ToString("O", CultureInfo.InvariantCulture),
                ["verschillen"] = new JsonArray(vereist.Order(StringComparer.Ordinal).Select(v => (JsonNode)v).ToArray()),
            };
            var pad = Path.Combine(Runs, id, "akkoord.json");
            Schrijf(pad, akkoord);
            if (akkoordSoort == "cutover")
            {
                var uitkomst = await _proces.DraaiAsync(
                    ["akkoord-controle", "--rapport=" + Path.Combine(Runs, id, "rapport.json"), "--akkoord=" + pad], _kort, CancellationToken.None).ConfigureAwait(false);
                Schrijf(Path.Combine(Runs, id, "controle.json"), new JsonObject
                {
                    ["overstap_toegestaan"] = uitkomst.Exitcode == 0,
                    ["exitcode"] = uitkomst.Exitcode,
                    ["melding"] = OvernameProces.Melding(uitkomst.Exitcode),
                    ["tijd"] = _klok.GetUtcNow().ToString("O", CultureInfo.InvariantCulture),
                });
            }

            _log.LogInformation("Jelly Leon: overname-akkoord ({Soort}) opgeslagen voor run {Run}.", akkoordSoort, id);
        }
        finally
        {
            _slot.Release();
        }

        return Run(id);
    }

    public void Dispose() => _slot.Dispose();

    [GeneratedRegex(@"^[0-9]{8}T[0-9]{12}Z-(inventaris|proefrun|overzetting)$")]
    public static partial Regex RunId();

    /// <summary>De pagina mag alleen kleine letters in een pad zetten (ADR-0032); de map heet <c>20260101T…Z-proefrun</c>.</summary>
    internal static string Canoniek(string id) =>
        id.Length > 22 ? id[..22].ToUpperInvariant() + id[22..].ToLowerInvariant() : id;

    private static JsonObject LegeInstellingen() => new() { ["emby_url"] = null, ["paden"] = new JsonArray(), ["gebruikers"] = new JsonArray() };

    private static HashSet<string> Verschillen(JsonNode rapport) =>
        (rapport["akkoord"]?["verschillen"] as JsonArray ?? []).Select(v => v!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);

    private static bool AkkoordKlopt(JsonNode rapport, JsonNode akkoord, string soort) =>
        (string?)akkoord["schema"] == AkkoordSchema
        && (string?)akkoord["soort"] == soort
        && (string?)akkoord["rapport_inhoud_sha256"] == (string?)rapport["inhoud_sha256"]
        && (soort != "plan" || (string?)akkoord["plan_sha256"] == (string?)rapport["plan_sha256"])
        && Verschillen(rapport).IsSubsetOf((akkoord["verschillen"] as JsonArray ?? []).Select(v => (string?)v ?? string.Empty));

    private async Task VoerUitAsync(string stap, List<string>? argumenten)
    {
        int? code = null;
        string? run = null;
        try
        {
            if (argumenten is null)
            {
                (code, run) = await InventarisAsync().ConfigureAwait(false);
            }
            else
            {
                var uitkomst = await _proces.DraaiAsync(argumenten, _lang, CancellationToken.None).ConfigureAwait(false);
                code = uitkomst.Exitcode;
                run = RunUit(uitkomst.Slotregel, "map");
            }
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception or JlException)
        {
            code = 1;
            _log.LogWarning("Jelly Leon: overnamestap {Stap} kon niet starten ({Soort}).", stap, fout.GetType().Name);
        }
        finally
        {
            try
            {
                var bestand = LeesAssistent();
                if (code == 9)
                {
                    bestand["doel_gestopt"] = true;
                }
                else if (stap == "proefrun" && code == 0)
                {
                    bestand.Remove("doel_gestopt");
                }

                bestand["laatste"] = new JsonObject
                {
                    ["stap"] = stap,
                    ["exitcode"] = code,
                    ["melding"] = OvernameProces.Melding(code),
                    ["run"] = run,
                    ["tijd"] = _klok.GetUtcNow().ToString("O", CultureInfo.InvariantCulture),
                };
                SchrijfAssistent(bestand);
            }
            catch (JlException)
            {
                // De stand blijft bij de vorige uitkomst; het scherm toont de run in de lijst.
            }
            finally
            {
                lock (_stand)
                {
                    _bezig = null;
                }

                _slot.Release();
            }

            _log.LogInformation("Jelly Leon: overnamestap {Stap} klaar (exitcode {Code}).", stap, code?.ToString(CultureInfo.InvariantCulture) ?? "onderbroken");
        }
    }

    /// <summary>Inventaris (D07) en daarna het blijvende exportarchief in dezelfde run; zonder code 0 volgt er niets.</summary>
    private async Task<(int? Code, string? Run)> InventarisAsync()
    {
        var emby = EmbyArgumenten();
        var inventaris = await _proces.DraaiAsync(["inventaris", .. emby, "--werkmap=" + _werkmap], _lang, CancellationToken.None).ConfigureAwait(false);
        var run = RunUit(inventaris.Slotregel, "inventaris");
        if (inventaris.Exitcode != 0 || run is null)
        {
            return (inventaris.Exitcode == 0 ? 1 : inventaris.Exitcode, run);
        }

        var export = await _proces.DraaiAsync(["export", .. emby, "--uitvoer=" + Path.Combine(Runs, run, "emby-export.json")], _lang, CancellationToken.None).ConfigureAwait(false);
        return (export.Exitcode, run);
    }

    private List<string> EmbyArgumenten()
    {
        var url = (string?)LeesAssistent()["instellingen"]?["emby_url"];
        var uit = new List<string>();
        if (url is not null)
        {
            uit.Add("--emby-url=" + url);
        }

        uit.Add("--emby-sleutel-bestand=" + _geheimen.BestandsPad(EmbySleutel));
        return uit;
    }

    private List<string> Basis(string commando, string jlUrl, string? run)
    {
        var instellingen = LeesAssistent()["instellingen"] as JsonObject ?? LegeInstellingen();
        List<string> uit = [commando, .. EmbyArgumenten(), "--jl-url=" + jlUrl, "--jl-sleutel-bestand=" + _geheimen.BestandsPad(JlSleutel), "--werkmap=" + _werkmap];
        uit.AddRange((instellingen["paden"] as JsonArray ?? []).Select(p => "--pad=" + (string?)p));
        uit.AddRange((instellingen["gebruikers"] as JsonArray ?? []).Select(g => "--gebruiker=" + (string?)g));
        if (run is not null)
        {
            uit.Add("--akkoord=" + Path.Combine(Runs, run, "akkoord.json"));
        }

        return uit;
    }

    /// <summary>De run-ID uit de slotregel van de tool: de map van de run, of de map van het genoemde bestand.</summary>
    private static string? RunUit(string? slotregel, string veld)
    {
        try
        {
            var waarde = (string?)(slotregel is null ? null : JsonNode.Parse(slotregel))?[veld];
            var naam = waarde is null ? null : Path.GetFileName(veld == "map" ? waarde.TrimEnd('/') : Path.GetDirectoryName(waarde));
            return naam is not null && RunId().IsMatch(naam) ? naam : null;
        }
        catch (Exception fout) when (fout is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private IEnumerable<string> RunIds() =>
        Directory.Exists(Runs)
            ? Directory.EnumerateDirectories(Runs).Select(Path.GetFileName).OfType<string>().Where(n => RunId().IsMatch(n)).Order(StringComparer.Ordinal).Reverse()
            : [];

    private (string Soort, JsonObject Rapport) LeesRun(string id)
    {
        if (!RunId().IsMatch(id))
        {
            throw Fouten.NietGevonden();
        }

        var soort = id[(id.LastIndexOf('-') + 1)..];
        return (soort, LeesJson(Path.Combine(Runs, id, soort == "inventaris" ? "inventaris.json" : "rapport.json")) ?? throw Fouten.NietGevonden());
    }

    private bool Ingesteld(string naam) => _geheimen.Lees(naam, 4096) is { Length: > 0 };

    private JsonObject LeesAssistent() => LeesJson(Assistent) ?? new JsonObject { ["instellingen"] = LegeInstellingen(), ["laatste"] = null };

    private void SchrijfAssistent(JsonObject inhoud)
    {
        lock (_stand)
        {
            Schrijf(Assistent, inhoud);
        }
    }

    private void Schrijf(string pad, JsonObject inhoud)
    {
        try
        {
            _bestanden.MaakMap(Path.GetDirectoryName(pad)!);
            _bestanden.SchrijfAtomisch(pad, JsonSerializer.SerializeToUtf8Bytes(inhoud, _json));
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            throw Fouten.OpslagOnbeschikbaar();
        }
    }

    private static JsonObject? LeesJson(string pad)
    {
        try
        {
            return File.Exists(pad) ? JsonNode.Parse(File.ReadAllBytes(pad)) as JsonObject : null;
        }
        catch (JsonException)
        {
            return null;
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            throw Fouten.OpslagOnbeschikbaar();
        }
    }
}
