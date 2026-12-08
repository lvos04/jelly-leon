using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>Wat de server over één afspeelsessie weet (uit de sessiegebeurtenis en de transcodejob). Geen titel, geen pad.</summary>
internal sealed record Waarneming(string Methode, string Combinatie, string Redenen, bool Hardware, string? Versneller, bool VideoDirect, bool JobLoopt,
    bool AudioDirect = true, int? AudioKanalenNaar = null, long? BitrateKbps = null);

/// <summary>Een uitkomst zoals een client die meldt (E3, F5.5.2).</summary>
internal sealed record ClientUitkomst(string SessieId, string ItemId, string Methode, string Uitkomst, int? EersteBeeldMs, int? HaperMs, string? TerugvalVan, string? Combinatie, int? BandbreedteTestKbps = null);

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

    // Toevoegend (migratie 7, B03-067): debuggegevens per sessie; kolommen met standaardwaarde, bestaande rijen blijven.
    private const string Migratie7 =
        "ALTER TABLE playback_outcome ADD COLUMN audio_direct INTEGER NOT NULL DEFAULT 1;"
        + "ALTER TABLE playback_outcome ADD COLUMN audio_kanalen_naar INTEGER;"
        + "ALTER TABLE playback_outcome ADD COLUMN bitrate_kbps INTEGER;"
        + "ALTER TABLE playback_outcome ADD COLUMN bandbreedte_test_kbps INTEGER;"
        + "ALTER TABLE playback_outcome ADD COLUMN lane_rol TEXT;"
        + "ALTER TABLE playback_outcome ADD COLUMN werkklasse TEXT;"
        + "ALTER TABLE playback_outcome ADD COLUMN node TEXT;"
        + "ALTER TABLE playback_outcome ADD COLUMN door_planner INTEGER NOT NULL DEFAULT 0;";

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
    public void RegistreerWaarneming(Guid gebruiker, string apparaatId, string client, string clientVersie, string sessieId, string? itemId, Waarneming w, DateTimeOffset nu, Lanetoewijzing? lane = null)
    {
        var apparaat = ApparaatPseudoniem(apparaatId);
        var hmac = GebruikerHmac(gebruiker);
        var item = string.IsNullOrEmpty(itemId) ? null : "o_" + _geheimen.OpaakId("item", itemId);
        Db.Transactioneel(v =>
        {
            WerkApparaatBij(v, apparaat, hmac, client, clientVersie, nu);
            JlDatabase.Voer(v, """
                INSERT INTO playback_outcome(sessie, apparaat, gebruiker_hmac, item, combinatie, methode, redenen, hardware, versneller, video_direct, job, uitkomst, gestart, bijgewerkt,
                  audio_direct, audio_kanalen_naar, bitrate_kbps, lane_rol, werkklasse, node, door_planner)
                VALUES($s, $a, $g, $i, $c, $m, $r, $h, $x, $vd, $j, $u, $nu, $nu, $ad, $ak, $bk, $lr, $wk, $nd, $dp)
                ON CONFLICT(sessie) DO NOTHING
                """, ("$s", SessiePseudoniem(sessieId)), ("$a", apparaat), ("$g", hmac), ("$i", item), ("$c", w.Combinatie), ("$m", w.Methode),
                ("$r", w.Redenen), ("$h", w.Hardware ? 1 : 0), ("$x", w.Versneller), ("$vd", w.VideoDirect ? 1 : 0), ("$j", w.JobLoopt ? 1 : 0),
                ("$u", Onbekend), ("$nu", nu.ToUnixTimeSeconds()), ("$ad", w.AudioDirect ? 1 : 0), ("$ak", w.AudioKanalenNaar), ("$bk", w.BitrateKbps),
                ("$lr", lane?.Rol), ("$wk", lane?.Werkklasse), ("$nd", lane?.NodeId), ("$dp", lane is { DoorPlanner: true } ? 1 : 0));
        });
    }

    /// <summary>PlaybackProgress: alleen schrijven als methode, redenen of transcode veranderd zijn (bijvoorbeeld een terugval).</summary>
    public int WerkWaarnemingBij(string sessieId, Waarneming w, DateTimeOffset nu) => Db.Met(v => JlDatabase.Voer(v, """
        UPDATE playback_outcome SET
          terugval_van = CASE WHEN methode <> $m AND terugval_van IS NULL AND methode <> 'transcode' THEN methode ELSE terugval_van END,
          methode = $m, redenen = $r, hardware = $h, versneller = $x, video_direct = $vd, job = $j,
          audio_direct = $ad, audio_kanalen_naar = COALESCE($ak, audio_kanalen_naar), bitrate_kbps = COALESCE($bk, bitrate_kbps),
          combinatie = CASE WHEN $c = $leeg THEN combinatie ELSE $c END, bijgewerkt = $nu
        WHERE sessie = $s AND gestopt IS NULL
          AND (methode <> $m OR audio_direct <> $ad OR redenen <> $r OR hardware <> $h OR job <> $j OR video_direct <> $vd OR ($c <> $leeg AND combinatie <> $c))
        """, ("$s", SessiePseudoniem(sessieId)), ("$m", w.Methode), ("$r", w.Redenen), ("$h", w.Hardware ? 1 : 0), ("$x", w.Versneller),
        ("$vd", w.VideoDirect ? 1 : 0), ("$j", w.JobLoopt ? 1 : 0), ("$ad", w.AudioDirect ? 1 : 0), ("$ak", w.AudioKanalenNaar), ("$bk", w.BitrateKbps), ("$c", w.Combinatie), ("$leeg", Combinatie.Leeg), ("$nu", nu.ToUnixTimeSeconds())));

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
                  terugval_van = COALESCE($t, terugval_van), bandbreedte_test_kbps = COALESCE($bt, bandbreedte_test_kbps), combinatie = CASE WHEN $c IS NULL THEN combinatie ELSE $c END, bijgewerkt = $nu
                WHERE sessie = $s AND (uitkomst <> $u OR ($bt IS NOT NULL AND bandbreedte_test_kbps IS NULL))
                """, ("$s", sessie), ("$u", u.Uitkomst), ("$bt", u.BandbreedteTestKbps), ("$ef", u.EersteBeeldMs), ("$hm", u.HaperMs), ("$t", u.TerugvalVan), ("$c", u.Combinatie),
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

    /// <summary>
    /// De DV-afspeelbevestigingen van MediaGuard naast die van Jelly Leon (S-G4-42): alleen gelezen via de viewerclient.
    /// <c>status</c> is <c>ok</c> of <c>onbekend</c> (MediaGuard niet bereikbaar, geen viewerrol of geen weg); nooit een lege lijst
    /// als MediaGuard niet antwoordde, zodat de pagina nooit "gelijk" kan tonen.
    /// </summary>
    public async Task<JsonObject> MediaGuardDvAsync(CancellationToken annulering)
    {
        var lijst = await _mediaGuard.DvBevestigingenAsync(annulering).ConfigureAwait(false);
        return new JsonObject
        {
            ["status"] = lijst is null ? "onbekend" : "ok",
            ["items"] = new JsonArray((lijst ?? []).Select(k => (JsonNode)new JsonObject
            {
                ["client"] = k.Client,
                ["server"] = k.Server,
                ["container"] = k.Container,
                ["codec"] = k.Codec,
                ["dv_profile"] = k.DvProfile,
            }).ToArray()),
        };
    }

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

    /// <summary>
    /// E5 ("Waarom?"): uitleg voor de eigen sessie (zelfde apparaat of zelfde account) of voor een beheerder; anders 403, onbekend 404.
    /// Het kwaliteitslabel is <c>null</c> als beeld en geluid origineel zijn (BG-29 a); <c>feedback_requested</c> is alleen waar als
    /// het afspelen mislukte (BG-29 b). De regels (<c>applied_rules</c>) komen alleen waar het profieladvies aan staat.
    /// </summary>
    public JsonObject Uitleg(string sessieId, string? apparaatId, Guid? gebruiker, bool beheerder)
    {
        var (rij, rol, optIn, rapport) = Db.Met(v =>
        {
            var r = JlDatabase.Rijen(v,
                "SELECT apparaat, gebruiker_hmac, methode, redenen, hardware, versneller, video_direct, uitkomst, terugval_van, combinatie, "
                + "audio_direct, audio_kanalen_naar, bitrate_kbps, bandbreedte_test_kbps, lane_rol, werkklasse, node, door_planner FROM playback_outcome WHERE sessie = $s",
                ("$s", SessiePseudoniem(sessieId))).FirstOrDefault() ?? throw Fouten.NietGevonden();
            var d = JlDatabase.Rijen(v, "SELECT rol, client_advice FROM device_profile WHERE apparaat = $a", ("$a", (string)r[0]!)).FirstOrDefault();
            var p = JlDatabase.Scalar(v, "SELECT rapport FROM playback_capability WHERE apparaat = $a ORDER BY ontvangen DESC, rowid DESC LIMIT 1", ("$a", (string)r[0]!)) as string;
            return (r, ClientRol.Bepaal((string?)d?[0]), d is not null && Convert.ToInt64(d[1], CultureInfo.InvariantCulture) == 1, p is null ? null : JsonNode.Parse(p) as JsonObject);
        });
        var eigen = (apparaatId is not null && (string)rij[0]! == ApparaatPseudoniem(apparaatId))
            || (gebruiker is { } g && (string)rij[1]! == GebruikerHmac(g));
        if (!eigen && !beheerder)
        {
            throw Fouten.Verboden("other_session");
        }

        long Getal(int i) => Convert.ToInt64(rij[i], CultureInfo.InvariantCulture);
        long? OptGetal(int i) => rij[i] is null ? null : Getal(i);
        var methode = (string)rij[2]!;
        var transcode = methode == "transcode";
        var redenen = ((string)rij[3]!).Split(',', StringSplitOptions.RemoveEmptyEntries);
        var hardware = Getal(4) == 1;
        var videoDirect = Getal(6) == 1;
        var audioDirect = Getal(10) == 1;
        var uitkomst = (string)rij[7]!;
        var combinatie = (JsonObject)JsonNode.Parse((string)rij[9]!)!;
        var kanalenVan = (int?)combinatie["audio_channels"];
        var kanalenNaar = (int?)OptGetal(11);
        var ondertitel = (string?)combinatie["subtitle_format"];
        var ingebrand = ondertitel is not null && transcode && !videoDirect && redenen.Contains("SubtitleCodecNotSupported");
        var label = Kwaliteit(transcode, hardware, videoDirect, audioDirect, (string?)combinatie["video_range"], redenen, ingebrand, kanalenVan, kanalenNaar);
        var besluit = AfspeelRegels.Beslis(AfspeelRegels.Invoer(ClientRol.AdviesAan(rol, optIn), combinatie, rapport));
        var lane = (string?)rij[14];
        return new JsonObject
        {
            ["play_session_id"] = sessieId,
            ["method"] = ApiMethode(methode),
            ["role"] = rol,
            ["reasons"] = new JsonArray(redenen.Select(r => (JsonNode)r).ToArray()),
            ["reasons_nl"] = new JsonArray(AfspeelRegels.RedenenNl(redenen).Select(r => (JsonNode)r).ToArray()),
            ["applied_rules"] = new JsonArray(besluit.Regels.Select(r => (JsonNode)r.Code).ToArray()),
            ["rules_nl"] = new JsonArray(besluit.Regels.Select(r => (JsonNode)r.TekstNl).ToArray()),
            ["outcome"] = uitkomst,
            ["fallback_from"] = rij[8] is string van ? ApiMethode(van) : null,
            ["combination"] = combinatie,
            ["hardware"] = new JsonObject
            {
                ["acceleration"] = transcode ? (string?)rij[5] ?? "none" : "none",
                ["lane_role"] = !transcode ? "unknown" : lane ?? (hardware ? "single_node" : "software"),
                ["node_id"] = (string?)rij[16],
                ["work_class"] = (string?)rij[15],
                ["routing"] = Getal(17) == 1 ? "planned" : "passthrough",
            },
            ["audio"] = new JsonObject { ["action"] = audioDirect ? "direct" : kanalenVan is { } v && kanalenNaar is { } n && n < v ? "downmix" : "transcode", ["channels_from"] = (long?)kanalenVan, ["channels_to"] = (long?)(audioDirect ? kanalenVan : kanalenNaar) },
            ["subtitle"] = new JsonObject
            {
                ["delivery"] = ondertitel is null ? null : ingebrand ? "Encode" : "External",
                ["burn_in_reason"] = ingebrand ? AfspeelRegels.RedenNl("SubtitleCodecNotSupported") : null,
            },
            ["bandwidth"] = new JsonObject { ["max_streaming_bitrate"] = OptGetal(12), ["bitrate_test_kbps"] = OptGetal(13) },
            ["quality_label"] = label is null ? null : new JsonObject { ["code"] = label.Value.Code, ["text_nl"] = label.Value.Tekst, ["reasons"] = new JsonArray(redenen.Select(r => (JsonNode)r).ToArray()) },
            ["feedback_requested"] = _mislukt.Contains(uitkomst),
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

    /// <summary>BG-29 a: een label alleen als beeld of geluid afwijkt van het origineel; anders <c>null</c>.</summary>
    internal static (string Code, string Tekst)? Kwaliteit(bool transcode, bool hardware, bool videoDirect, bool audioDirect, string? bereik, string[] redenen, bool ingebrand, int? kanalenVan, int? kanalenNaar)
    {
        if (!transcode && audioDirect)
        {
            return null;
        }

        var plek = hardware ? "GPU" : "software";
        if (ingebrand)
        {
            return ("subtitle_burned_in", "Ondertitel ingebrand");
        }

        if (!videoDirect)
        {
            var dolby = bereik?.StartsWith("DOVI", StringComparison.Ordinal) == true;
            if (redenen.Contains("VideoRangeTypeNotSupported") && (dolby || bereik is "HDR10" or "HDR10Plus" or "HLG"))
            {
                return dolby ? ("dolby_vision_converted", $"Dolby Vision omgezet ({plek})") : ("hdr_to_sdr", $"HDR → SDR omgezet ({plek})");
            }

            return hardware ? ("video_transcoded", "Beeld omgezet (GPU)") : ("software_transcode", "Omgezet zonder hardwareversnelling");
        }

        if (!audioDirect)
        {
            return kanalenVan is { } v && kanalenNaar is { } n && n < v
                ? ("audio_downmix", $"Geluid omgezet: {Kanalen(v)} → {Kanalen(n)}")
                : ("audio_transcoded", "Beeld origineel, geluid omgezet");
        }

        return null;
    }

    private static string Kanalen(int n) => n switch { 1 => "mono", 2 => "stereo", 6 => "5.1", 8 => "7.1", _ => n + " kanalen" };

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
        ["key"] = sleutel,
        ["starts"] = 0,
        ["direct_play_ok"] = 0,
        ["direct_stream"] = 0,
        ["transcode"] = 0,
        ["failed"] = 0,
        ["hw_share"] = null,
        ["avg_first_frame_ms"] = null,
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
