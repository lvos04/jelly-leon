using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// B03-068: de opt-in per apparaat door een beheerder (E12) en de serverzijdige correctie voor stock-clients (C4a, ADR-0050).
/// Standaard staat <c>server_correction</c> uit; dan wijzigt het filter niets. Aan geldt hij alleen voor een stock-client en
/// alleen beperkend: Direct Play uit voor een combinatie met een actieve weigerregel van dat ene apparaat (invariant I1).
/// </summary>
internal sealed partial class DevicesModule
{
    /// <summary>De profielnaam van de MediaGuard-afspeeltest: altijd uitgesloten (I4, HARDE EIS).</summary>
    public const string MediaGuardProfiel = "MediaGuard afspeeltest";

    /// <summary>Wat "alles van F5 verwijderen" bewust laat staan (F5.4.3).</summary>
    public static readonly string[] Restanten =
    [
        "devices.db (leeg schema; de server leest het bestand niet)",
        "de gedeelde geheimenmap van de plugin (ook van andere modules)",
        "encoding.xml zoals laatst bevestigd (terugzetten alleen via de GPU-assistent)",
    ];

    // Toevoegend (migratie 6): één kolom met standaardwaarde 0 (uit); bestaande rijen blijven.
    private const string Migratie6 = "ALTER TABLE device_profile ADD COLUMN server_correction INTEGER NOT NULL DEFAULT 0;";

    // Buiten de export: de GPU-tabellen van F5 (migratie 3) gaan alleen weg met "alles van F5 verwijderen".
    private static readonly string[] _gpuTabellen = ["encoding_backup", "gpu_capacity", "gpu_mapping"];

    // Weigerregels die de server toepast: alleen actief of bevestigd, alleen direct_play deny.
    private const string CorrectieSql = """
        SELECT r.scope FROM learned_rule r JOIN device_profile d ON d.apparaat = r.apparaat
        WHERE r.apparaat = $a AND d.server_correction = 1 AND d.rol IN ('stock_native','unknown')
          AND r.soort = 'restrict' AND r.staat IN ('actief','bevestigd') AND json_extract(r.effect, '$.direct_play') = 'deny'
        ORDER BY r.id
        """;

    private static readonly TimeSpan _correctieTtl = TimeSpan.FromSeconds(5);
    private long _correctieGeldigTot = long.MinValue;
    private int _correctieAan;

    /// <summary>
    /// Of minstens één apparaat <c>server_correction</c> heeft (voor het goedkope standaardpad van het filter). Hooguit 5 s oud;
    /// E12 en "alles verwijderen" maken het meteen ongeldig. Zonder database: nee (het filter maakt geen bestand aan).
    /// </summary>
    public bool HeeftServerCorrectie()
    {
        var nu = _klok.GetUtcNow().UtcTicks;
        if (nu < Interlocked.Read(ref _correctieGeldigTot))
        {
            return Volatile.Read(ref _correctieAan) == 1;
        }

        var aan = Db.Bestaat && Db.Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM device_profile WHERE server_correction = 1")) > 0;
        Volatile.Write(ref _correctieAan, aan ? 1 : 0);
        Interlocked.Exchange(ref _correctieGeldigTot, nu + _correctieTtl.Ticks);
        return aan;
    }

    /// <summary>De scopes van de weigerregels die de server voor dit apparaat (ruwe DeviceId uit de sessie) toepast; meestal leeg.</summary>
    public IReadOnlyList<string> CorrectieScopes(string apparaatId)
    {
        var apparaat = ApparaatPseudoniem(apparaatId);
        return Db.Met(v => JlDatabase.Rijen(v, CorrectieSql, ("$a", apparaat)).Select(r => (string)r[0]!).ToList());
    }

    /// <summary>
    /// E12: de opt-in van een apparaat door een beheerder (op pseudoniem). <c>server_correction</c> alleen voor een stock-client
    /// (409 <c>not_stock_client</c>); een MediaGuard-apparaat nooit (409 <c>device_excluded</c>). Onbekend 404, verouderde ETag 412.
    /// </summary>
    public (JsonObject Stand, string Etag) ZetBeheerCorrectie(string apparaat, bool? clientAdvice, bool? serverCorrectie, string ifMatch, DateTimeOffset nu)
    {
        var (stand, etag, gewijzigd) = Db.Transactioneel(v =>
        {
            var rij = JlDatabase.Rijen(v, "SELECT client, rol, client_advice, server_correction FROM device_profile WHERE apparaat = $a", ("$a", apparaat)).FirstOrDefault()
                ?? throw Fouten.NietGevonden();
            var huidig = ProfielEtag(v, apparaat);
            if (!string.Equals(ifMatch, huidig, StringComparison.Ordinal))
            {
                throw Fouten.PreconditieMislukt(huidig);
            }

            if (((string?)rij[0] ?? string.Empty).Contains("MediaGuard", StringComparison.OrdinalIgnoreCase))
            {
                throw Fouten.Conflict("device_excluded");
            }

            var rol = ClientRol.Bepaal((string?)rij[1]);
            if (serverCorrectie == true && !ClientRol.IsStock(rol))
            {
                throw Fouten.Conflict("not_stock_client");
            }

            var advies = clientAdvice ?? Convert.ToInt64(rij[2], CultureInfo.InvariantCulture) == 1;
            var correctie = serverCorrectie ?? Convert.ToInt64(rij[3], CultureInfo.InvariantCulture) == 1;
            var gewijzigd = JlDatabase.Voer(v, """
                UPDATE device_profile SET client_advice = $c, server_correction = $s, advies_versie = advies_versie + 1
                WHERE apparaat = $a AND (client_advice <> $c OR server_correction <> $s)
                """, ("$c", advies ? 1 : 0), ("$s", correctie ? 1 : 0), ("$a", apparaat)) > 0;
            if (gewijzigd && (advies || correctie))
            {
                ActiveerWaargenomen(v, apparaat, nu.ToUnixTimeSeconds());
            }

            var regels = correctie ? JlDatabase.Rijen(v, CorrectieSql.Replace("SELECT r.scope", "SELECT r.id", StringComparison.Ordinal), ("$a", apparaat)).Select(r => (JsonNode)(string)r[0]!).ToArray() : [];
            return (new JsonObject { ["client_advice"] = advies, ["server_correction"] = correctie, ["effective_rules"] = new JsonArray(regels) }, ProfielEtag(v, apparaat), gewijzigd);
        });
        Interlocked.Exchange(ref _correctieGeldigTot, long.MinValue);
        if (gewijzigd)
        {
            _outbox.Meld(ModuleSlug, "media.device_profile.correction_changed", "device", apparaat,
                new JsonObject { ["client_advice"] = stand["client_advice"]!.DeepClone(), ["server_correction"] = stand["server_correction"]!.DeepClone() });
        }

        return (stand, etag);
    }

    /// <summary>
    /// "Alles van F5 verwijderen" (F5.4.3): dezelfde controle als de opruimactie (actuele export, hooguit 24 uur oud), en daarna
    /// ook de GPU-tabellen (toewijzing, capaciteit en de back-up van encoding.xml). Proefdraaien telt alleen.
    /// </summary>
    public JsonObject WisAlles(string exportSha256, bool dryRun, TimeProvider klok)
    {
        var resultaat = Gegevensbeheer.Wis(exportSha256, dryRun, klok);
        var extra = Db.Transactioneel(v =>
        {
            var aantallen = new JsonObject();
            foreach (var tabel in _gpuTabellen)
            {
                aantallen[tabel] = JlDatabase.Getal(v, "SELECT COUNT(*) FROM main." + tabel);
                if (!dryRun)
                {
                    JlDatabase.Voer(v, "DELETE FROM main." + tabel);
                }
            }

            return aantallen;
        });
        Interlocked.Exchange(ref _correctieGeldigTot, long.MinValue);
        resultaat["also_removed"] = extra;
        resultaat["remaining"] = new JsonArray(Restanten.Select(r => (JsonNode)r).ToArray());
        return resultaat;
    }

    private static bool CorrectieAan(SqliteConnection v, string apparaat) =>
        JlDatabase.Getal(v, "SELECT COUNT(*) FROM device_profile WHERE apparaat = $a AND server_correction = 1 AND rol IN ('stock_native','unknown')", ("$a", apparaat)) > 0;
}
