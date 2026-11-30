using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// De ene definitie van clientrollen aan de serverkant (F5.3.3, <c>ClientRole</c> uit F5.5.1). Een onbekende of ontbrekende
/// rol telt als stock: geen profieladvies.
/// </summary>
internal static class ClientRol
{
    public const string Web = "jelly_leon_web";
    public const string App = "jelly_leon_app";
    public const string OfficieelServerweb = "official_app_serverweb";
    public const string StockNative = "stock_native";
    public const string Onbekend = "unknown";

    public static readonly string[] Alle = [Web, App, OfficieelServerweb, StockNative, Onbekend];

    /// <summary>Een gemelde rol naar een rol uit de lijst; al het andere wordt <c>unknown</c>.</summary>
    public static string Bepaal(string? gemeld) => gemeld is not null && Alle.Contains(gemeld, StringComparer.Ordinal) ? gemeld : Onbekend;

    /// <summary>
    /// Of het profieladvies aan staat: Jelly Leon-web en -app altijd; een officiële app met serverweb alleen na opt-in per
    /// apparaat; stock-native en onbekend nooit (stock-native krijgt alleen C4 na opt-in door een beheerder, B03-068).
    /// </summary>
    public static bool AdviesAan(string rol, bool clientAdvice) => rol switch
    {
        Web or App => true,
        OfficieelServerweb => clientAdvice,
        _ => false,
    };
}

/// <summary>
/// B03-065 (serverdeel): proberapport (E2), profieladvies met ETag (E1) en de opt-in voor het eigen apparaat (E8b). Regels en
/// opties komen met de geleerde profielen (B03-066); tot dan is het advies leeg en verandert het geen profiel.
/// </summary>
internal sealed partial class DevicesModule
{
    public const int ProbesPerMinuut = 1;
    public const int ProbesPerApparaat = 3;

    // Toevoegend (migratie 4): drie kolommen met een standaardwaarde en een nieuwe tabel; bestaande rijen blijven.
    private const string Migratie4 =
        "ALTER TABLE device_profile ADD COLUMN rol TEXT NOT NULL DEFAULT 'unknown';"
        + "ALTER TABLE device_profile ADD COLUMN client_advice INTEGER NOT NULL DEFAULT 0;"
        + "ALTER TABLE device_profile ADD COLUMN advies_versie INTEGER NOT NULL DEFAULT 0;"
        + "CREATE TABLE playback_capability(id TEXT PRIMARY KEY, apparaat TEXT NOT NULL, client_versie TEXT NOT NULL, suite_versie TEXT NOT NULL, "
        + "rapport TEXT NOT NULL, ontvangen INTEGER NOT NULL);"
        + "CREATE INDEX playback_capability_apparaat ON playback_capability(apparaat);";

    private const string WisProbeSql = "DELETE FROM playback_capability WHERE apparaat IN (SELECT apparaat FROM device_profile WHERE gebruiker_hmac = $g);";

    private readonly ConcurrentDictionary<string, long> _laatsteProbe = new(StringComparer.Ordinal);

    /// <summary>De ETag van de apparaatstand (rol, opt-in, adviesversie) voor E6 en de If-Match van E8b.</summary>
    public string ProfielEtag(string apparaatId) => Db.Met(v => ProfielEtag(v, ApparaatPseudoniem(apparaatId)));

    /// <summary>E1: het advies voor het eigen apparaat met een ETag over de exacte antwoordbytes.</summary>
    public (JsonObject Advies, string Etag) Advies(string apparaatId, string? gemeldeRol, string? clientVersie)
    {
        var apparaat = ApparaatPseudoniem(apparaatId);
        var advies = Db.Met(v =>
        {
            var rij = JlDatabase.Rijen(v, "SELECT rol, client_advice, advies_versie FROM device_profile WHERE apparaat = $a", ("$a", apparaat)).FirstOrDefault();
            var rol = gemeldeRol is null ? ClientRol.Bepaal((string?)rij?[0]) : ClientRol.Bepaal(gemeldeRol);
            var optIn = rij is not null && Convert.ToInt64(rij[1], CultureInfo.InvariantCulture) == 1;
            var aan = ClientRol.AdviesAan(rol, optIn);
            var probe = aan && JlDatabase.Getal(v, "SELECT COUNT(*) FROM playback_capability WHERE apparaat = $a AND ($cv IS NULL OR client_versie = $cv)",
                ("$a", apparaat), ("$cv", clientVersie)) == 0;
            return new JsonObject
            {
                ["device_id"] = apparaat,
                ["advice_version"] = rij is null ? 0 : Convert.ToInt64(rij[2], CultureInfo.InvariantCulture),
                ["advice_active"] = aan,
                ["role"] = rol,
                ["rules"] = new JsonArray(),
                ["options"] = new JsonObject(),
                ["probe_requested"] = probe,
                ["server_correction"] = false,
            };
        });
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(advies.ToJsonString()));
        return (advies, "\"" + Convert.ToHexStringLower(hash)[..32] + "\"");
    }

    /// <summary>E2: een schema-geldig proberapport opslaan (de laatste drie per apparaat). Hooguit één per minuut per apparaat.</summary>
    /// <returns>De ID van het opgeslagen rapport.</returns>
    public string SlaProbeOp(Guid gebruiker, string apparaatId, JsonObject rapport, DateTimeOffset nu)
    {
        var apparaat = ApparaatPseudoniem(apparaatId);
        var minuut = nu.ToUnixTimeSeconds() / 60;
        if (_laatsteProbe.TryGetValue(apparaat, out var vorige) && vorige == minuut)
        {
            throw Fouten.TeVeelVerzoeken((int)(60 - (nu.ToUnixTimeSeconds() % 60)));
        }

        _laatsteProbe[apparaat] = minuut;
        if (_laatsteProbe.Count > 10_000)
        {
            foreach (var oud in _laatsteProbe.Where(p => p.Value != minuut).Select(p => p.Key).ToArray())
            {
                _laatsteProbe.TryRemove(oud, out _);
            }
        }

        var client = rapport["client"] as JsonObject;
        var clientVersie = (string?)client?["version"] ?? Onbekend;
        var rol = ClientRol.Bepaal((string?)client?["role"]);
        var id = Guid.NewGuid().ToString();
        Db.Transactioneel(v =>
        {
            WerkApparaatBij(v, apparaat, GebruikerHmac(gebruiker), (string?)client?["name"] ?? Onbekend, clientVersie, nu);
            JlDatabase.Voer(v, "UPDATE device_profile SET rol = $r, advies_versie = advies_versie + 1 WHERE apparaat = $a", ("$r", rol), ("$a", apparaat));
            JlDatabase.Voer(v, "INSERT INTO playback_capability(id, apparaat, client_versie, suite_versie, rapport, ontvangen) VALUES($id, $a, $cv, $s, $r, $nu)",
                ("$id", id), ("$a", apparaat), ("$cv", clientVersie), ("$s", (string)rapport["suite_version"]!), ("$r", rapport.ToJsonString()), ("$nu", nu.ToUnixTimeSeconds()));
            JlDatabase.Voer(v, """
                DELETE FROM playback_capability WHERE apparaat = $a AND id NOT IN
                  (SELECT id FROM playback_capability WHERE apparaat = $a ORDER BY ontvangen DESC, rowid DESC LIMIT $n)
                """, ("$a", apparaat), ("$n", ProbesPerApparaat));
        });
        return id;
    }

    /// <summary>E8b: de opt-in voor profieladvies op het eigen apparaat zetten, alleen met de actuele ETag (If-Match).</summary>
    public (JsonObject Stand, string Etag) ZetCorrectie(Guid gebruiker, string apparaatId, bool clientAdvice, string ifMatch, DateTimeOffset nu)
    {
        var apparaat = ApparaatPseudoniem(apparaatId);
        var (stand, etag, gewijzigd) = Db.Transactioneel(v =>
        {
            var huidig = ProfielEtag(v, apparaat);
            if (!string.Equals(ifMatch, huidig, StringComparison.Ordinal))
            {
                throw Fouten.PreconditieMislukt(huidig);
            }

            WerkApparaatBij(v, apparaat, GebruikerHmac(gebruiker), Onbekend, Onbekend, nu);
            var gewijzigd = JlDatabase.Voer(v, "UPDATE device_profile SET client_advice = $c, advies_versie = advies_versie + 1 WHERE apparaat = $a AND client_advice <> $c",
                ("$c", clientAdvice ? 1 : 0), ("$a", apparaat)) > 0;
            var rol = (string)JlDatabase.Scalar(v, "SELECT rol FROM device_profile WHERE apparaat = $a", ("$a", apparaat))!;
            return (new JsonObject { ["client_advice"] = clientAdvice, ["role"] = rol }, ProfielEtag(v, apparaat), gewijzigd);
        });
        if (gewijzigd)
        {
            _outbox.Meld(ModuleSlug, "media.device_profile.correction_changed", "device", apparaat, (JsonObject)stand.DeepClone());
        }

        return (stand, etag);
    }

    private static string ProfielEtag(SqliteConnection v, string apparaat) =>
        "\"v" + JlDatabase.Getal(v, "SELECT COALESCE((SELECT advies_versie FROM device_profile WHERE apparaat = $a), 0)", ("$a", apparaat)).ToString(CultureInfo.InvariantCulture) + "\"";
}
