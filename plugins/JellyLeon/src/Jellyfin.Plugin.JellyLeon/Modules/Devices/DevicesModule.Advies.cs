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

    /// <summary>Of de rol een stock-client is (stock-native of onbekend): alleen daar mag een beheerder <c>server_correction</c> zetten.</summary>
    public static bool IsStock(string rol) => rol is StockNative or Onbekend;
}

/// <summary>
/// B03-065 (serverdeel): proberapport (E2), profieladvies met ETag (E1) en de opt-in voor het eigen apparaat (E8b). Regels en
/// opties komen uit de geleerde profielen (B03-066, DevicesModule.Regels.cs).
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
        var advies = Db.Transactioneel(v =>
        {
            var optIn = JlDatabase.Getal(v, "SELECT COALESCE((SELECT client_advice FROM device_profile WHERE apparaat = $a), 0)", ("$a", apparaat)) == 1;
            var rol = Rol(v, apparaat, gemeldeRol);
            var aan = ClientRol.AdviesAan(rol, optIn);
            var (regels, opties) = aan ? GeleverdeRegels(v, apparaat) : (new JsonArray(), new JsonObject());
            var rij = JlDatabase.Rijen(v, "SELECT advies_versie FROM device_profile WHERE apparaat = $a", ("$a", apparaat)).FirstOrDefault();
            // Een probe vragen mag op de gemelde rol: dat geeft geen advies, alleen een rapport van het eigen apparaat.
            var probe = ClientRol.AdviesAan(ClientRol.Bepaal(gemeldeRol ?? rol), optIn) && JlDatabase.Getal(v, "SELECT COUNT(*) FROM playback_capability WHERE apparaat = $a AND ($cv IS NULL OR client_versie = $cv)",
                ("$a", apparaat), ("$cv", clientVersie)) == 0;
            return new JsonObject
            {
                ["device_id"] = apparaat,
                ["advice_version"] = rij is null ? 0 : Convert.ToInt64(rij[0], CultureInfo.InvariantCulture),
                ["advice_active"] = aan,
                ["role"] = rol,
                ["rules"] = regels,
                ["options"] = opties,
                ["probe_requested"] = probe,
                ["server_correction"] = false,
            };
        });
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(advies.ToJsonString()));
        return (advies, "\"" + Convert.ToHexStringLower(hash)[..32] + "\"");
    }

    /// <summary>
    /// R-TECH-1: de rol uit de laatste probe weegt. Een gemelde rol (query) telt alleen als die niet ruimer is: geeft hij
    /// advies waar de opgeslagen rol dat niet doet, dan geldt de opgeslagen rol.
    /// </summary>
    private static string Rol(SqliteConnection v, string apparaat, string? gemeldeRol)
    {
        var rij = JlDatabase.Rijen(v, "SELECT rol, client_advice FROM device_profile WHERE apparaat = $a", ("$a", apparaat)).FirstOrDefault();
        var opgeslagen = ClientRol.Bepaal((string?)rij?[0]);
        var optIn = rij is not null && Convert.ToInt64(rij[1], CultureInfo.InvariantCulture) == 1;
        var gemeld = gemeldeRol is null ? opgeslagen : ClientRol.Bepaal(gemeldeRol);
        return ClientRol.AdviesAan(gemeld, optIn) && !ClientRol.AdviesAan(opgeslagen, optIn) ? opgeslagen : gemeld;
    }

    /// <summary>E2: een schema-geldig proberapport opslaan (de laatste drie per apparaat). Hooguit één per minuut per apparaat.</summary>
    /// <returns>De ID van het opgeslagen rapport en de nieuwe verruimende voorstellen.</returns>
    public (string Id, JsonArray Afgeleid) SlaProbeOp(Guid gebruiker, string apparaatId, JsonObject rapport, DateTimeOffset nu)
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
        var afgeleid = Db.Transactioneel(v =>
        {
            WerkApparaatBij(v, apparaat, GebruikerHmac(gebruiker), (string?)client?["name"] ?? Onbekend, clientVersie, nu);
            JlDatabase.Voer(v, "UPDATE device_profile SET rol = $r, advies_versie = advies_versie + 1 WHERE apparaat = $a", ("$r", rol), ("$a", apparaat));
            JlDatabase.Voer(v, "INSERT INTO playback_capability(id, apparaat, client_versie, suite_versie, rapport, ontvangen) VALUES($id, $a, $cv, $s, $r, $nu)",
                ("$id", id), ("$a", apparaat), ("$cv", clientVersie), ("$s", (string)rapport["suite_version"]!), ("$r", rapport.ToJsonString()), ("$nu", nu.ToUnixTimeSeconds()));
            JlDatabase.Voer(v, """
                DELETE FROM playback_capability WHERE apparaat = $a AND id NOT IN
                  (SELECT id FROM playback_capability WHERE apparaat = $a ORDER BY ontvangen DESC, rowid DESC LIMIT $n)
                """, ("$a", apparaat), ("$n", ProbesPerApparaat));
            return StelVoor(v, apparaat, rapport, nu.ToUnixTimeSeconds())
                .Select(r => RegelJson(JlDatabase.Rijen(v, $"SELECT {RegelKolommen} FROM learned_rule WHERE id = $id", ("$id", r))[0])).ToList();
        });
        foreach (var regel in afgeleid)
        {
            _outbox.Meld(ModuleSlug, "media.device_profile.proposed", "device", apparaat, new JsonObject { ["rule_id"] = (string?)regel["rule_id"], ["kind"] = Verruimend });
        }

        return (id, new JsonArray(afgeleid.Select(r => (JsonNode)r).ToArray()));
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
            if (gewijzigd && clientAdvice)
            {
                ActiveerWaargenomen(v, apparaat, nu.ToUnixTimeSeconds());
            }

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
