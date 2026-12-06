using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>Wat de server over één afspeelsessie weet (uit de sessiegebeurtenis en de transcodejob). Geen titel, geen pad.</summary>
internal sealed record Waarneming(string Methode, string Combinatie, string Redenen, bool Hardware, string? Versneller, bool VideoDirect, bool JobLoopt);

/// <summary>Een uitkomst zoals een client die meldt (E3, F5.5.2).</summary>
internal sealed record ClientUitkomst(string SessieId, string ItemId, string Methode, string Uitkomst, int? EersteBeeldMs, int? HaperMs, string? TerugvalVan, string? Combinatie);

/// <summary>
/// F5-S1 (B03-061): afspeeluitkomsten van alle clients. Een uitkomst bewaart een combinatiesleutel en nooit een titel; het
/// itempseudoniem alleen 24 uur, de ruwe rij volgens <c>bewaar_dagen</c> (standaard 30), daarna alleen een telling per
/// apparaat en combinatie. Gebruikers staan hier alleen als HMAC; de module weigert of wijzigt nooit een afspeelstart.
/// </summary>
internal sealed partial class DevicesModule
{
    public const int UitkomstenPerMinuut = 60;
    public const string Onbekend = "onbekend";

    // Toevoegend: de prototypetabel playback_sessions blijft staan en gevuld (geen gegevens weg).
    private const string Migratie2 =
        "CREATE TABLE device_profile(apparaat TEXT PRIMARY KEY, client TEXT NOT NULL, client_versie TEXT NOT NULL, gebruiker_hmac TEXT NOT NULL, "
        + "eerst INTEGER NOT NULL, laatst INTEGER NOT NULL, staat TEXT NOT NULL DEFAULT 'actief');"
        + "CREATE INDEX device_profile_gebruiker ON device_profile(gebruiker_hmac);"
        + "CREATE TABLE playback_outcome(sessie TEXT PRIMARY KEY, apparaat TEXT NOT NULL, gebruiker_hmac TEXT NOT NULL, item TEXT, "
        + "combinatie TEXT NOT NULL, methode TEXT NOT NULL, terugval_van TEXT, redenen TEXT NOT NULL, hardware INTEGER NOT NULL, versneller TEXT, "
        + "video_direct INTEGER NOT NULL, job INTEGER NOT NULL, uitkomst TEXT NOT NULL, eerste_beeld_ms INTEGER, haper_ms INTEGER, "
        + "gestart INTEGER NOT NULL, bijgewerkt INTEGER NOT NULL, gestopt INTEGER);"
        + "CREATE INDEX playback_outcome_gestart ON playback_outcome(gestart);"
        + "CREATE INDEX playback_outcome_apparaat ON playback_outcome(apparaat);"
        + "CREATE INDEX playback_outcome_gebruiker ON playback_outcome(gebruiker_hmac);"
        + "CREATE TABLE outcome_aggregate(apparaat TEXT NOT NULL, combinatie TEXT NOT NULL, methode TEXT NOT NULL, uitkomst TEXT NOT NULL, "
        + "aantal INTEGER NOT NULL, laatst_dag INTEGER NOT NULL, PRIMARY KEY(apparaat, combinatie, methode, uitkomst));";

    // Eén SQL voor de tabellen en de pre-migratiekopieën: eerst alles van de apparaten van dit account, dan zijn eigen rijen.
    private const string WisHmacSql = """
        DELETE FROM playback_outcome WHERE gebruiker_hmac = $g OR apparaat IN (SELECT apparaat FROM device_profile WHERE gebruiker_hmac = $g);
        DELETE FROM outcome_aggregate WHERE apparaat IN (SELECT apparaat FROM device_profile WHERE gebruiker_hmac = $g);
        DELETE FROM device_profile WHERE gebruiker_hmac = $g;
        """;

    private static readonly string[] _mislukt = ["stall", "decode_error", "network_error", "unsupported"];
    private readonly ConcurrentDictionary<string, (long Minuut, int Aantal)> _tempo = new(StringComparer.Ordinal);

    /// <summary>Gets a value indicating whether de laatste apparaatafstemming door de stroomonderbreker is bevroren.</summary>
    public bool AfstemmingBevroren { get; private set; }

    public bool HeeftOpslag => Db.Bestaat;

    public string ApparaatPseudoniem(string apparaatId) => "o_" + _geheimen.OpaakId("apparaat", apparaatId);

    public string SessiePseudoniem(string sessieId) => "o_" + _geheimen.OpaakId("sessie", sessieId);

    public string GebruikerHmac(Guid gebruiker) => _geheimen.AccountPseudoniem(gebruiker);

    /// <summary>Begin van een afspeelsessie (PlaybackStart): apparaat bijwerken en één uitkomstrij per sessie.</summary>
    public void RegistreerWaarneming(Guid gebruiker, string apparaatId, string client, string clientVersie, string sessieId, string? itemId, Waarneming w, DateTimeOffset nu)
    {
        var apparaat = ApparaatPseudoniem(apparaatId);
        var hmac = GebruikerHmac(gebruiker);
        var item = string.IsNullOrEmpty(itemId) ? null : "o_" + _geheimen.OpaakId("item", itemId);
        Db.Transactioneel(v =>
        {
            WerkApparaatBij(v, apparaat, hmac, client, clientVersie, nu);
            JlDatabase.Voer(v, """
                INSERT INTO playback_outcome(sessie, apparaat, gebruiker_hmac, item, combinatie, methode, redenen, hardware, versneller, video_direct, job, uitkomst, gestart, bijgewerkt)
                VALUES($s, $a, $g, $i, $c, $m, $r, $h, $x, $vd, $j, $u, $nu, $nu)
                ON CONFLICT(sessie) DO NOTHING
                """, ("$s", SessiePseudoniem(sessieId)), ("$a", apparaat), ("$g", hmac), ("$i", item), ("$c", w.Combinatie), ("$m", w.Methode),
                ("$r", w.Redenen), ("$h", w.Hardware ? 1 : 0), ("$x", w.Versneller), ("$vd", w.VideoDirect ? 1 : 0), ("$j", w.JobLoopt ? 1 : 0),
                ("$u", Onbekend), ("$nu", nu.ToUnixTimeSeconds()));
        });
    }

    /// <summary>PlaybackProgress: alleen schrijven als methode, redenen of transcode veranderd zijn (bijvoorbeeld een terugval).</summary>
    public int WerkWaarnemingBij(string sessieId, Waarneming w, DateTimeOffset nu) => Db.Met(v => JlDatabase.Voer(v, """
        UPDATE playback_outcome SET
          terugval_van = CASE WHEN methode <> $m AND terugval_van IS NULL AND methode <> 'transcode' THEN methode ELSE terugval_van END,
          methode = $m, redenen = $r, hardware = $h, versneller = $x, video_direct = $vd, job = $j,
          combinatie = CASE WHEN $c = $leeg THEN combinatie ELSE $c END, bijgewerkt = $nu
        WHERE sessie = $s AND gestopt IS NULL
          AND (methode <> $m OR redenen <> $r OR hardware <> $h OR job <> $j OR video_direct <> $vd OR ($c <> $leeg AND combinatie <> $c))
        """, ("$s", SessiePseudoniem(sessieId)), ("$m", w.Methode), ("$r", w.Redenen), ("$h", w.Hardware ? 1 : 0), ("$x", w.Versneller),
        ("$vd", w.VideoDirect ? 1 : 0), ("$j", w.JobLoopt ? 1 : 0), ("$c", w.Combinatie), ("$leeg", Combinatie.Leeg), ("$nu", nu.ToUnixTimeSeconds())));

    /// <summary>PlaybackStopped: het einde vastleggen. Een uitkomst die de client meldde blijft staan.</summary>
    public void SluitWaarneming(string sessieId, DateTimeOffset nu) => Db.Met(v => JlDatabase.Voer(v,
        "UPDATE playback_outcome SET gestopt = $nu, bijgewerkt = $nu WHERE sessie = $s AND gestopt IS NULL",
        ("$s", SessiePseudoniem(sessieId)), ("$nu", nu.ToUnixTimeSeconds())));

    /// <summary>E3: een uitkomst van de client voor een sessie van het eigen apparaat. Andermans sessie geeft 403.</summary>
    /// <returns>De ID's van regels die door deze uitkomst veranderden (leren na een mislukte Direct Play).</returns>
    public JsonArray MeldClientUitkomst(Guid gebruiker, string apparaatId, ClientUitkomst u, DateTimeOffset nu)
    {
        var apparaat = ApparaatPseudoniem(apparaatId);
        var minuut = nu.ToUnixTimeSeconds() / 60;
        var tempo = _tempo.AddOrUpdate(apparaat, (minuut, 1), (_, oud) => oud.Minuut == minuut ? (minuut, oud.Aantal + 1) : (minuut, 1));
        if (tempo.Aantal > UitkomstenPerMinuut)
        {
            throw Fouten.TeVeelVerzoeken((int)(60 - (nu.ToUnixTimeSeconds() % 60)));
        }

        if (_tempo.Count > 10_000)
        {
            foreach (var oud in _tempo.Where(p => p.Value.Minuut != minuut).Select(p => p.Key).ToArray())
            {
                _tempo.TryRemove(oud, out _);
            }
        }

        var sessie = SessiePseudoniem(u.SessieId);
        var hmac = GebruikerHmac(gebruiker);
        var (nieuw, gewijzigd) = Db.Transactioneel(v =>
        {
            var eigenaar = JlDatabase.Scalar(v, "SELECT apparaat FROM playback_outcome WHERE sessie = $s", ("$s", sessie)) as string;
            if (eigenaar is not null && eigenaar != apparaat)
            {
                throw Fouten.Verboden("other_device");
            }

            if (eigenaar is null)
            {
                // De server zag deze sessie (nog) niet: de rij komt van de client, met een eigen apparaatrij.
                WerkApparaatBij(v, apparaat, hmac, Onbekend, Onbekend, nu);
                JlDatabase.Voer(v, """
                    INSERT INTO playback_outcome(sessie, apparaat, gebruiker_hmac, item, combinatie, methode, redenen, hardware, video_direct, job, uitkomst, gestart, bijgewerkt)
                    VALUES($s, $a, $g, $i, $c, $m, '', 0, $vd, 0, $u, $nu, $nu)
                    """, ("$s", sessie), ("$a", apparaat), ("$g", hmac), ("$i", "o_" + _geheimen.OpaakId("item", u.ItemId)),
                    ("$c", u.Combinatie ?? Combinatie.Leeg), ("$m", u.Methode), ("$vd", u.Methode == "transcode" ? 0 : 1), ("$u", Onbekend),
                    ("$nu", nu.ToUnixTimeSeconds()));
            }

            var bijgewerkt = JlDatabase.Voer(v, """
                UPDATE playback_outcome SET uitkomst = $u, eerste_beeld_ms = COALESCE($ef, eerste_beeld_ms), haper_ms = COALESCE($hm, haper_ms),
                  terugval_van = COALESCE($t, terugval_van), combinatie = CASE WHEN $c IS NULL THEN combinatie ELSE $c END, bijgewerkt = $nu
                WHERE sessie = $s AND uitkomst <> $u
                """, ("$s", sessie), ("$u", u.Uitkomst), ("$ef", u.EersteBeeldMs), ("$hm", u.HaperMs), ("$t", u.TerugvalVan), ("$c", u.Combinatie),
                ("$nu", nu.ToUnixTimeSeconds()));
            string? regel = null;
            if (bijgewerkt > 0 && (_mislukt.Contains(u.Uitkomst) || u.TerugvalVan == "direct_play"))
            {
                var combinatie = (string)JlDatabase.Scalar(v, "SELECT combinatie FROM playback_outcome WHERE sessie = $s", ("$s", sessie))!;
                regel = Leer(v, apparaat, combinatie, nu.ToUnixTimeSeconds());
            }

            return (bijgewerkt, regel);
        });
        if (nieuw > 0 && _mislukt.Contains(u.Uitkomst))
        {
            _outbox.Meld(ModuleSlug, "media.playback_attempt.failed", "playback_session", sessie, new JsonObject
            {
                ["method"] = u.Methode,
                ["outcome"] = u.Uitkomst,
                ["fallback_from"] = u.TerugvalVan,
            });
        }

        return gewijzigd is null ? [] : [gewijzigd];
    }

    /// <summary>E6: het eigen apparaat. Een kind krijgt geen statistiek (F5.4.4).</summary>
    public JsonObject Zelf(string apparaatId, bool kind, DateTimeOffset nu) => Detail(ApparaatPseudoniem(apparaatId), kind, nu);

    /// <summary>E10: een apparaat voor de beheerder (op pseudoniem); onbekend geeft 404.</summary>
    public JsonObject Beheerdetail(string apparaat, DateTimeOffset nu) =>
        Db.Met(v => JlDatabase.Getal(v, "SELECT COUNT(*) FROM device_profile WHERE apparaat = $a", ("$a", apparaat))) == 0
            ? throw Fouten.NietGevonden()
            : Detail(apparaat, false, nu);

    /// <summary>De ETag van de apparaatstand op pseudoniem.</summary>
    public string ProfielEtagVan(string apparaat) => Db.Met(v => ProfielEtag(v, apparaat));

    private JsonObject Detail(string apparaat, bool kind, DateTimeOffset nu)
    {
        return Db.Met(v =>
        {
            var rij = JlDatabase.Rijen(v, "SELECT client, client_versie, staat, eerst, laatst, rol, client_advice, server_correction FROM device_profile WHERE apparaat = $a", ("$a", apparaat)).FirstOrDefault();
            var json = new JsonObject
            {
                ["device_id"] = apparaat,
                ["role"] = ClientRol.Bepaal((string?)rij?[5]),
                ["client"] = (string?)rij?[0],
                ["client_version"] = (string?)rij?[1],
                ["state"] = (string?)rij?[2] ?? "onbekend",
                ["first_seen"] = rij is null ? null : Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(rij[3], CultureInfo.InvariantCulture))),
                ["last_seen"] = rij is null ? null : Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(rij[4], CultureInfo.InvariantCulture))),
                ["rules"] = AlleRegels(v, apparaat),
                ["client_advice"] = rij is not null && Convert.ToInt64(rij[6], CultureInfo.InvariantCulture) == 1,
                ["server_correction"] = rij is not null && Convert.ToInt64(rij[7], CultureInfo.InvariantCulture) == 1,
                ["observed_at"] = Core.Outbox.Outbox.Iso(nu),
            };
            if (!kind)
            {
                json["stats"] = Groepen(v, "apparaat = $a", "'zelf'", [("$a", apparaat)]).FirstOrDefault()?.DeepClone() ?? LegeGroep("zelf");
            }

            return json;
        });
    }

    /// <summary>E5: uitleg voor de eigen sessie (zelfde apparaat of zelfde account) of voor een beheerder; anders 403, onbekend 404.</summary>
    public JsonObject Uitleg(string sessieId, string? apparaatId, Guid? gebruiker, bool beheerder)
    {
        var rij = Db.Met(v => JlDatabase.Rijen(v,
            "SELECT apparaat, gebruiker_hmac, methode, redenen, hardware, versneller, video_direct, uitkomst, terugval_van, combinatie FROM playback_outcome WHERE sessie = $s",
            ("$s", SessiePseudoniem(sessieId))).FirstOrDefault()) ?? throw Fouten.NietGevonden();
        var eigen = (apparaatId is not null && (string)rij[0]! == ApparaatPseudoniem(apparaatId))
            || (gebruiker is { } g && (string)rij[1]! == GebruikerHmac(g));
        if (!eigen && !beheerder)
        {
            throw Fouten.Verboden("other_session");
        }

        var methode = (string)rij[2]!;
        var redenen = ((string)rij[3]!).Split(',', StringSplitOptions.RemoveEmptyEntries);
        var hardware = Convert.ToInt64(rij[4], CultureInfo.InvariantCulture) == 1;
        var (code, tekst) = Kwaliteit(methode, hardware, Convert.ToInt64(rij[6], CultureInfo.InvariantCulture) == 1);
        return new JsonObject
        {
            ["play_session_id"] = sessieId,
            ["method"] = ApiMethode(methode),
            ["role"] = "unknown",
            ["reasons"] = new JsonArray(redenen.Select(r => (JsonNode)r).ToArray()),
            ["applied_rules"] = new JsonArray(),
            ["outcome"] = (string)rij[7]!,
            ["fallback_from"] = rij[8] is string van ? ApiMethode(van) : null,
            ["combination"] = JsonNode.Parse((string)rij[9]!),
            ["hardware"] = new JsonObject
            {
                ["acceleration"] = methode == "transcode" ? (string?)rij[5] ?? "none" : "none",
                ["lane_role"] = methode != "transcode" ? "unknown" : hardware ? "single_node" : "software",
                ["routing"] = "passthrough",
            },
            ["quality_label"] = new JsonObject { ["code"] = code, ["text_nl"] = tekst, ["reasons"] = new JsonArray(redenen.Select(r => (JsonNode)r).ToArray()) },
        };
    }

    /// <summary>E13: tellingen per client, apparaat of combinatie binnen een venster (alleen ruwe rijen binnen de bewaartermijn).</summary>
    public JsonObject Statistiek(DateTimeOffset van, DateTimeOffset tot, string groep) => Db.Met(v =>
    {
        var sleutel = groep switch
        {
            "client" => "COALESCE((SELECT client FROM device_profile d WHERE d.apparaat = playback_outcome.apparaat), 'onbekend')",
            "device" => "apparaat",
            "combination" => "combinatie",
            _ => throw new ArgumentOutOfRangeException(nameof(groep)),
        };
        return new JsonObject
        {
            ["window"] = new JsonObject { ["from"] = Core.Outbox.Outbox.Iso(van), ["to"] = Core.Outbox.Outbox.Iso(tot) },
            ["group_by"] = groep,
            ["groups"] = new JsonArray(Groepen(v, "gestart >= $van AND gestart <= $tot", sleutel,
                [("$van", van.ToUnixTimeSeconds()), ("$tot", tot.ToUnixTimeSeconds())]).ToArray()),
        };
    });

    /// <summary>E9: apparatenlijst voor de beheerder, met cursor (het laatste device_id) en limiet.</summary>
    public JsonObject Apparaten(string? cursor, int limiet, string? staat) => Db.Met(v =>
    {
        var rijen = JlDatabase.Rijen(v, """
            SELECT d.apparaat, d.client, d.client_versie, d.staat, d.eerst, d.laatst,
              (SELECT COUNT(*) FROM playback_outcome o WHERE o.apparaat = d.apparaat),
              (SELECT COUNT(*) FROM playback_outcome o WHERE o.apparaat = d.apparaat AND o.methode = 'direct_play')
            FROM device_profile d WHERE d.apparaat > $c AND ($s IS NULL OR d.staat = $s) ORDER BY d.apparaat LIMIT $l
            """, ("$c", cursor ?? string.Empty), ("$s", staat), ("$l", limiet + 1));
        var items = rijen.Take(limiet).Select(r =>
        {
            var starts = Convert.ToInt64(r[6], CultureInfo.InvariantCulture);
            return (JsonNode)new JsonObject
            {
                ["device_id"] = (string)r[0]!,
                ["client"] = (string)r[1]!,
                ["client_version"] = (string)r[2]!,
                ["state"] = (string)r[3]!,
                ["first_seen"] = Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[4], CultureInfo.InvariantCulture))),
                ["last_seen"] = Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[5], CultureInfo.InvariantCulture))),
                ["starts"] = starts,
                ["direct_play_ratio"] = starts == 0 ? null : Math.Round(Convert.ToInt64(r[7], CultureInfo.InvariantCulture) / (double)starts, 4),
            };
        }).ToArray();
        return new JsonObject
        {
            ["items"] = new JsonArray(items),
            ["next_cursor"] = rijen.Count > limiet ? (string)rijen[limiet - 1][0]! : null,
        };
    });

    /// <summary>
    /// Dagelijkse afstemming met de apparaten van de server: verdwenen of 365 dagen niet geziene apparaten worden
    /// <c>inactief</c>, nooit gewist. Zou dat meer dan 5 % of meer dan 50 apparaten tegelijk raken, dan bevriest de stap.
    /// </summary>
    /// <returns>Het aantal apparaten dat inactief werd.</returns>
    public int StemAf(IEnumerable<string> serverApparaten, DateTimeOffset nu)
    {
        var bekend = serverApparaten.Select(ApparaatPseudoniem).ToHashSet(StringComparer.Ordinal);
        return Db.Transactioneel(v =>
        {
            var actief = JlDatabase.Rijen(v, "SELECT apparaat, laatst FROM device_profile WHERE staat = 'actief'");
            var weg = actief.Where(r => !bekend.Contains((string)r[0]!)
                || Convert.ToInt64(r[1], CultureInfo.InvariantCulture) < nu.ToUnixTimeSeconds() - (365L * 86400)).Select(r => (string)r[0]!).ToList();
            AfstemmingBevroren = OrphanBreaker.MoetBevriezen(actief.Count, weg.Count);
            if (AfstemmingBevroren)
            {
                return 0;
            }

            foreach (var apparaat in weg)
            {
                JlDatabase.Voer(v, "UPDATE device_profile SET staat = 'inactief' WHERE apparaat = $a", ("$a", apparaat));
            }

            return weg.Count;
        });
    }

    internal static string ApiMethode(string methode) => methode switch
    {
        "transcode" => "Transcode",
        "direct_stream" => "DirectStream",
        _ => "DirectPlay",
    };

    internal static (string Code, string Tekst) Kwaliteit(string methode, bool hardware, bool videoDirect) => methode switch
    {
        "transcode" when videoDirect => ("audio_transcoded", "Beeld origineel, geluid omgezet"),
        "transcode" when !hardware => ("software_transcode", "Omgezet zonder hardwareversnelling"),
        "transcode" => ("video_transcoded", "Beeld omgezet"),
        _ => ("original", "Origineel"),
    };

    private static void WerkApparaatBij(SqliteConnection v, string apparaat, string hmac, string client, string clientVersie, DateTimeOffset nu)
    {
        ControleerHoofdversie(v, apparaat, Kort(clientVersie), nu.ToUnixTimeSeconds());
        JlDatabase.Voer(v, """
            INSERT INTO device_profile(apparaat, client, client_versie, gebruiker_hmac, eerst, laatst) VALUES($a, $c, $cv, $g, $nu, $nu)
            ON CONFLICT(apparaat) DO UPDATE SET gebruiker_hmac = $g, laatst = $nu, staat = 'actief',
              client = CASE WHEN $c = 'onbekend' THEN client ELSE $c END, client_versie = CASE WHEN $cv = 'onbekend' THEN client_versie ELSE $cv END
            """, ("$a", apparaat), ("$c", Kort(client)), ("$cv", Kort(clientVersie)), ("$g", hmac), ("$nu", nu.ToUnixTimeSeconds()));
    }

    private static string Kort(string tekst) => string.IsNullOrWhiteSpace(tekst) ? Onbekend : tekst.Length > 64 ? tekst[..64] : tekst;

    private static List<JsonObject> Groepen(SqliteConnection v, string waar, string sleutel, (string, object?)[] parameters) =>
        JlDatabase.Rijen(v, $"""
            SELECT {sleutel} AS k, COUNT(*),
              SUM(methode = 'direct_play' AND uitkomst NOT IN ('stall','decode_error','network_error','unsupported')),
              SUM(methode = 'direct_stream'), SUM(methode = 'transcode'),
              SUM(uitkomst IN ('stall','decode_error','network_error','unsupported')),
              SUM(methode = 'transcode' AND hardware = 1), AVG(eerste_beeld_ms)
            FROM playback_outcome WHERE {waar} GROUP BY k ORDER BY k
            """, parameters).Select(r =>
        {
            long Getal(int i) => Convert.ToInt64(r[i] ?? 0L, CultureInfo.InvariantCulture);
            return new JsonObject
            {
                ["key"] = (string)r[0]!,
                ["starts"] = Getal(1),
                ["direct_play_ok"] = Getal(2),
                ["direct_stream"] = Getal(3),
                ["transcode"] = Getal(4),
                ["failed"] = Getal(5),
                ["hw_share"] = Getal(4) == 0 ? null : Math.Round(Getal(6) / (double)Getal(4), 4),
                ["avg_first_frame_ms"] = r[7] is null ? null : (long)Math.Round(Convert.ToDouble(r[7], CultureInfo.InvariantCulture)),
            };
        }).ToList();

    private static JsonObject LegeGroep(string sleutel) => new()
    {
        ["key"] = sleutel, ["starts"] = 0, ["direct_play_ok"] = 0, ["direct_stream"] = 0, ["transcode"] = 0, ["failed"] = 0, ["hw_share"] = null, ["avg_first_frame_ms"] = null,
    };

    /// <summary>Bewaartermijnen: item na 24 uur leeg; ruwe rij na bewaar_dagen naar het aggregaat; aggregaat 365 dagen.</summary>
    private static void RuimUitkomstenOp(SqliteConnection v, DateTimeOffset nu)
    {
        var seconden = nu.ToUnixTimeSeconds();
        JlDatabase.Voer(v, "UPDATE playback_outcome SET item = NULL WHERE item IS NOT NULL AND gestart < $grens", ("$grens", seconden - 86400));
        const string Oud = "gestart < $nu - 86400 * COALESCE((SELECT bewaar_dagen FROM instellingen WHERE id=1), $standaard)";
        JlDatabase.Voer(v, $"""
            INSERT INTO outcome_aggregate(apparaat, combinatie, methode, uitkomst, aantal, laatst_dag)
            SELECT apparaat, combinatie, methode, uitkomst, COUNT(*), MAX(gestart) / 86400 FROM playback_outcome WHERE {Oud}
            GROUP BY apparaat, combinatie, methode, uitkomst
            ON CONFLICT(apparaat, combinatie, methode, uitkomst) DO UPDATE SET aantal = aantal + excluded.aantal, laatst_dag = MAX(laatst_dag, excluded.laatst_dag);
            DELETE FROM playback_outcome WHERE {Oud};
            DELETE FROM outcome_aggregate WHERE laatst_dag < $nu / 86400 - 365;
            DELETE FROM rule_decision WHERE wanneer < $nu - 365 * 86400;
            """, ("$nu", seconden), ("$standaard", StandaardDagen));
    }

    private int VerwijderHmacRijen(string hmac)
    {
        var rijen = Db.Transactioneel(v => JlDatabase.Voer(v, WisRegelSql + WisProbeSql + WisHmacSql, ("$g", hmac)));
        // Kopieën van vóór migratie 4 hebben nog geen playback_capability; daar alleen de oudere tabellen.
        Db.OntkoppelInKopieen("learned_rule", WisRegelSql + WisProbeSql + WisHmacSql, hmac);
        Db.OntkoppelInKopieen("playback_capability", WisProbeSql + WisHmacSql, hmac);
        Db.OntkoppelInKopieen("playback_outcome", WisHmacSql, hmac);
        return rijen;
    }

    private int TelHmacRijen(string hmac) => (int)Db.Met(v => JlDatabase.Getal(v,
        "SELECT (SELECT COUNT(*) FROM playback_outcome WHERE gebruiker_hmac = $g) + (SELECT COUNT(*) FROM device_profile WHERE gebruiker_hmac = $g)"
        + " + (SELECT COUNT(*) FROM rule_decision WHERE beslist_door_hmac = $g)",
        ("$g", hmac)));
}
