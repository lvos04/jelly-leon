using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// B03-066: geleerde profielen per apparaat. Beperkende regels worden actief na <see cref="RestrictThreshold"/> consistente
/// mislukkingen per apparaat en combinatie, en alleen waar het profieladvies aan staat. Verruimende regels worden alleen
/// actief na probe, een gelukte bevestigingsproef en een menselijke bevestiging (eigen apparaat zonder kinderprofiel, of een
/// beheerder). Een import zet verruimende regels terug naar <c>voorgesteld</c>. Bevestigde of afgewezen regels worden nooit
/// automatisch gewist; elke beslissing staat in <c>rule_decision</c> met een gepseudonimiseerde beslisser.
/// </summary>
internal sealed partial class DevicesModule
{
    /// <summary>Aantal consistente mislukkingen voordat een beperkende regel actief wordt (B03-066, standaard 2).</summary>
    public const int RestrictThreshold = 2;

    public const string Beperkend = "restrict";
    public const string Verruimend = "enable";
    public const string VerwijderdeGebruiker = "verwijderde gebruiker";

    public static readonly string[] Staten = ["waargenomen", "voorgesteld", "bevestigd", "actief", "ingetrokken", "te_herbevestigen"];
    public static readonly string[] Bronnen = ["probe", "outcome", "android_tv_report", "user", "admin", "import"];

    // Toevoegend (migratie 5): twee nieuwe tabellen; bestaande rijen blijven.
    private const string Migratie5 =
        "CREATE TABLE learned_rule(id TEXT PRIMARY KEY, apparaat TEXT NOT NULL, soort TEXT NOT NULL CHECK(soort IN ('restrict','enable')), "
        + "scope TEXT NOT NULL, effect TEXT NOT NULL, staat TEXT NOT NULL, bron TEXT NOT NULL, bewijs INTEGER NOT NULL DEFAULT 0, "
        + "beslist_rol TEXT, beslist_op INTEGER, versie INTEGER NOT NULL DEFAULT 1, bijgewerkt INTEGER NOT NULL, UNIQUE(apparaat, soort, scope, effect));"
        + "CREATE INDEX learned_rule_apparaat ON learned_rule(apparaat);"
        + "CREATE TABLE rule_decision(id INTEGER PRIMARY KEY AUTOINCREMENT, regel TEXT NOT NULL, apparaat TEXT NOT NULL, rol TEXT NOT NULL, "
        + "beslist_door_hmac TEXT NOT NULL, wanneer INTEGER NOT NULL, wat TEXT NOT NULL, waarom TEXT);"
        + "CREATE INDEX rule_decision_door ON rule_decision(beslist_door_hmac);"
        + "CREATE INDEX rule_decision_apparaat ON rule_decision(apparaat);";

    // Verwijderverzoek: regels en beslissingen over de apparaten van het account weg; elders wordt de beslisser gepseudonimiseerd.
    private const string WisRegelSql = """
        DELETE FROM learned_rule WHERE apparaat IN (SELECT apparaat FROM device_profile WHERE gebruiker_hmac = $g);
        DELETE FROM rule_decision WHERE apparaat IN (SELECT apparaat FROM device_profile WHERE gebruiker_hmac = $g);
        UPDATE rule_decision SET beslist_door_hmac = 'verwijderde gebruiker' WHERE beslist_door_hmac = $g;
        """;

    private const string RegelKolommen = "id, soort, scope, effect, staat, bron, bewijs, beslist_rol, beslist_op, versie";

    // Alleen deze regels komen in het advies. Een verruimende regel vraagt altijd een menselijke beslissing (I1, I2).
    private const string GeleverdSql =
        "((soort = 'restrict' AND staat IN ('actief','bevestigd')) OR (soort = 'enable' AND staat IN ('bevestigd','actief') AND beslist_rol IN ('user','admin')))";

    private static readonly string[] _boolOpties = ["supportsHdr10", "supportsHlg", "supportsDolbyVision", "supportsDts", "supportsTrueHd", "enablePgsRender"];
    private static readonly string[] _voorkeuren = ["remux", "audio_transcode", "video_transcode"];
    private static readonly string[] _voorwaarden = ["Equals", "NotEquals", "LessThanEqual", "GreaterThanEqual", "EqualsAny"];
    private static readonly Regex _regelId = new("^r_[0-9a-f]{32}$", RegexOptions.CultureInvariant);
    private static readonly Regex _apparaatId = new("^o_[0-9a-f]{32}$", RegexOptions.CultureInvariant);

    public static bool IsRegelId(string id) => _regelId.IsMatch(id);

    public static bool IsApparaatId(string id) => _apparaatId.IsMatch(id);

    /// <summary>Of een effect alleen beperkt: geen <c>allow</c>, geen optie die aan gaat (invariant I1).</summary>
    public static bool IsBeperkend(string effect)
    {
        var e = (JsonObject)JsonNode.Parse(effect)!;
        return (string?)e["direct_play"] is null or "deny"
            && (e["options"] as JsonObject ?? []).All(p => p.Key == "maxAudioChannels" || p.Value?.GetValue<bool>() == false);
    }

    /// <summary>E6/E10: alle regels van een apparaat (ook ingetrokken: historie).</summary>
    private static JsonArray AlleRegels(SqliteConnection v, string apparaat) => new(JlDatabase.Rijen(v,
        $"SELECT {RegelKolommen} FROM learned_rule WHERE apparaat = $a ORDER BY soort, id", ("$a", apparaat)).Select(r => (JsonNode)RegelJson(r)).ToArray());

    /// <summary>
    /// De regels en opties van het advies. Een bevestigde regel wordt bij levering <c>actief</c>. Beperkende opties winnen
    /// van verruimende (eerst aan, dan uit).
    /// </summary>
    private static (JsonArray Regels, JsonObject Opties) GeleverdeRegels(SqliteConnection v, string apparaat)
    {
        JlDatabase.Voer(v, $"UPDATE learned_rule SET staat = 'actief', versie = versie + 1 WHERE apparaat = $a AND staat = 'bevestigd' AND {GeleverdSql}", ("$a", apparaat));
        var rijen = JlDatabase.Rijen(v, $"SELECT {RegelKolommen} FROM learned_rule WHERE apparaat = $a AND {GeleverdSql} ORDER BY soort, id", ("$a", apparaat))
            .Where(r => (string)r[1]! == Verruimend || IsBeperkend((string)r[3]!)).ToList();
        var opties = new JsonObject();
        foreach (var r in rijen.OrderBy(r => (string)r[1]! == Beperkend))
        {
            foreach (var (naam, waarde) in JsonNode.Parse((string)r[3]!)!["options"] as JsonObject ?? [])
            {
                opties[naam] = naam == "maxAudioChannels" && opties[naam] is { } oud
                    ? Math.Min(oud.GetValue<int>(), waarde!.GetValue<int>())
                    : waarde!.DeepClone();
            }
        }

        return (new JsonArray(rijen.Select(r => (JsonNode)RegelJson(r)).ToArray()), opties);
    }

    /// <summary>
    /// Leren na een mislukte Direct Play (E3): mislukkingen sinds de laatste gelukte Direct Play voor deze combinatie. Eerst
    /// <c>waargenomen</c>; bij <see cref="RestrictThreshold"/> en profieladvies aan <c>actief</c>. Een menselijke beslissing
    /// blijft staan.
    /// </summary>
    /// <returns>De ID van een gewijzigde regel, of niets.</returns>
    private static string? Leer(SqliteConnection v, string apparaat, string combinatie, long nu)
    {
        if (combinatie == Combinatie.Leeg)
        {
            return null;
        }

        var fouten = 0;
        foreach (var r in JlDatabase.Rijen(v, "SELECT methode, uitkomst, terugval_van FROM playback_outcome WHERE apparaat = $a AND combinatie = $c ORDER BY gestart DESC, rowid DESC LIMIT 50",
            ("$a", apparaat), ("$c", combinatie)))
        {
            var directPlay = (string)r[0]! == "direct_play";
            if (directPlay && (string)r[1]! == "ok")
            {
                break;
            }

            if ((directPlay && _mislukt.Contains((string)r[1]!)) || (r[2] as string) == "direct_play")
            {
                fouten++;
            }
        }

        if (fouten == 0)
        {
            return null;
        }

        var effect = new JsonObject { ["direct_play"] = "deny" }.ToJsonString();
        var doel = fouten >= RestrictThreshold && AdviesAan(v, apparaat) ? "actief" : "waargenomen";
        var bestaand = JlDatabase.Rijen(v, "SELECT id, staat FROM learned_rule WHERE apparaat = $a AND soort = 'restrict' AND scope = $s AND effect = $e",
            ("$a", apparaat), ("$s", combinatie), ("$e", effect)).FirstOrDefault();
        if (bestaand is null)
        {
            var id = NieuweRegelId();
            JlDatabase.Voer(v, "INSERT INTO learned_rule(id, apparaat, soort, scope, effect, staat, bron, bewijs, bijgewerkt) VALUES($id, $a, 'restrict', $s, $e, $st, 'outcome', $b, $nu)",
                ("$id", id), ("$a", apparaat), ("$s", combinatie), ("$e", effect), ("$st", doel), ("$b", fouten), ("$nu", nu));
            if (doel == "actief")
            {
                Audit(v, id, apparaat, "systeem", "systeem", nu, "activate", null);
            }

            return id;
        }

        var (regel, staat) = ((string)bestaand[0]!, (string)bestaand[1]!);
        if (staat is not ("waargenomen" or "actief"))
        {
            return null;
        }

        var nieuw = staat == "actief" ? staat : doel;
        JlDatabase.Voer(v, "UPDATE learned_rule SET bewijs = $b, staat = $st, versie = versie + 1, bijgewerkt = $nu WHERE id = $id",
            ("$b", fouten), ("$st", nieuw), ("$nu", nu), ("$id", regel));
        if (nieuw != staat)
        {
            Audit(v, regel, apparaat, "systeem", "systeem", nu, "activate", null);
        }

        return regel;
    }

    /// <summary>Na een opt-in: waargenomen beperkende regels die de drempel al haalden, worden actief.</summary>
    private static void ActiveerWaargenomen(SqliteConnection v, string apparaat, long nu)
    {
        foreach (var r in JlDatabase.Rijen(v, "SELECT id FROM learned_rule WHERE apparaat = $a AND soort = 'restrict' AND staat = 'waargenomen' AND bewijs >= $d",
            ("$a", apparaat), ("$d", RestrictThreshold)))
        {
            JlDatabase.Voer(v, "UPDATE learned_rule SET staat = 'actief', versie = versie + 1, bijgewerkt = $nu WHERE id = $id", ("$nu", nu), ("$id", r[0]));
            Audit(v, (string)r[0]!, apparaat, "systeem", "systeem", nu, "activate", null);
        }
    }

    /// <summary>E2: verruimende voorstellen uit een proberapport. Een bestaande regel (ook een afgewezen) komt niet terug.</summary>
    private static List<string> StelVoor(SqliteConnection v, string apparaat, JsonObject rapport, long nu)
    {
        var resultaten = (rapport["results"] as JsonArray ?? []).OfType<JsonObject>().Where(r => (bool?)r["supported"] == true).Select(r => r["config"] as JsonObject ?? []).ToList();
        bool Steunt(Func<JsonObject, bool> past) => resultaten.Any(past);
        var hdrScherm = (bool?)rapport["display"]?["dynamic_range_high"] == true;
        var doorgifte = (rapport["audio"]?["passthrough"] as JsonArray ?? []).Select(p => ((string?)p)?.ToLowerInvariant()).ToHashSet();
        var voorstellen = new List<(string Scope, string Optie)>();
        if (hdrScherm && Steunt(c => (string?)c["transfer_function"] == "pq"))
        {
            voorstellen.Add((Combinatie.Scope(videoBereik: "HDR10"), "supportsHdr10"));
        }

        if (hdrScherm && Steunt(c => (string?)c["transfer_function"] == "hlg"))
        {
            voorstellen.Add((Combinatie.Scope(videoBereik: "HLG"), "supportsHlg"));
        }

        if (hdrScherm && Steunt(c => ((string?)c["content_type"] ?? string.Empty).Contains("dvh", StringComparison.OrdinalIgnoreCase)))
        {
            voorstellen.Add((Combinatie.Scope(videoBereik: "DOVI"), "supportsDolbyVision"));
        }

        if (doorgifte.Contains("dts"))
        {
            voorstellen.Add((Combinatie.Scope(audioCodec: "dts"), "supportsDts"));
        }

        if (doorgifte.Contains("truehd"))
        {
            voorstellen.Add((Combinatie.Scope(audioCodec: "truehd"), "supportsTrueHd"));
        }

        var nieuw = new List<string>();
        foreach (var (scope, optie) in voorstellen)
        {
            var effect = new JsonObject { ["options"] = new JsonObject { [optie] = true } }.ToJsonString();
            var id = NieuweRegelId();
            if (JlDatabase.Voer(v, """
                INSERT INTO learned_rule(id, apparaat, soort, scope, effect, staat, bron, bijgewerkt) VALUES($id, $a, 'enable', $s, $e, 'voorgesteld', 'probe', $nu)
                ON CONFLICT(apparaat, soort, scope, effect) DO NOTHING
                """, ("$id", id), ("$a", apparaat), ("$s", scope), ("$e", effect), ("$nu", nu)) > 0)
            {
                nieuw.Add(id);
            }
        }

        return nieuw;
    }

    /// <summary>
    /// E7/E11: een menselijke beslissing over één regel (If-Match is de ETag van de regel). <c>confirm</c> van een verruimende
    /// regel vraagt een probe en een gelukte testsessie in de scope, na het voorstel. Afwijzen of intrekken maakt de regel
    /// <c>ingetrokken</c>; het volgende advies is weer het eerdere profiel.
    /// </summary>
    public (JsonObject Regel, string Etag) Beslis(string apparaat, string regelId, string besluit, string rol, Guid beslisser, string? testSessie, string? reden, string ifMatch, DateTimeOffset nu)
    {
        var tijd = nu.ToUnixTimeSeconds();
        var (regel, gebeurtenis) = Db.Transactioneel(v =>
        {
            var r = JlDatabase.Rijen(v, $"SELECT {RegelKolommen}, bijgewerkt FROM learned_rule WHERE id = $id AND apparaat = $a", ("$id", regelId), ("$a", apparaat)).FirstOrDefault()
                ?? throw Fouten.NietGevonden();
            var huidig = RegelEtag(Convert.ToInt64(r[9], CultureInfo.InvariantCulture));
            if (!string.Equals(ifMatch, huidig, StringComparison.Ordinal))
            {
                throw Fouten.PreconditieMislukt(huidig);
            }

            var (soort, scope, staat) = ((string)r[1]!, (string)r[2]!, (string)r[4]!);
            var beslist = r[7] is "user" or "admin";
            string nieuw;
            if (besluit == "confirm")
            {
                if (staat == "ingetrokken" || (beslist && staat is "bevestigd" or "actief"))
                {
                    throw Fouten.Conflict("decision_exists");
                }

                if (soort == Verruimend)
                {
                    var sinds = Convert.ToInt64(r[10], CultureInfo.InvariantCulture);
                    var proef = testSessie is null ? null : JlDatabase.Rijen(v,
                        "SELECT combinatie FROM playback_outcome WHERE sessie = $s AND apparaat = $a AND methode = 'direct_play' AND uitkomst = 'ok' AND bijgewerkt >= $sinds",
                        ("$s", SessiePseudoniem(testSessie)), ("$a", apparaat), ("$sinds", sinds)).FirstOrDefault();
                    if (proef is null || !Combinatie.Valt(scope, (string)proef[0]!)
                        || JlDatabase.Getal(v, "SELECT COUNT(*) FROM playback_capability WHERE apparaat = $a", ("$a", apparaat)) == 0)
                    {
                        throw Fouten.Conflict("test_session_required");
                    }
                }

                nieuw = "bevestigd";
            }
            else
            {
                if (staat == "ingetrokken")
                {
                    throw Fouten.Conflict("decision_exists");
                }

                nieuw = "ingetrokken";
            }

            JlDatabase.Voer(v, "UPDATE learned_rule SET staat = $st, beslist_rol = $rol, beslist_op = $nu, versie = versie + 1, bijgewerkt = $nu WHERE id = $id",
                ("$st", nieuw), ("$rol", rol), ("$nu", tijd), ("$id", regelId));
            Audit(v, regelId, apparaat, rol, GebruikerHmac(beslisser), tijd, besluit, reden);
            JlDatabase.Voer(v, "UPDATE device_profile SET advies_versie = advies_versie + 1 WHERE apparaat = $a", ("$a", apparaat));
            var na = JlDatabase.Rijen(v, $"SELECT {RegelKolommen} FROM learned_rule WHERE id = $id", ("$id", regelId))[0];
            return (RegelJson(na), nieuw == "bevestigd" ? "media.device_profile.confirmed" : "media.device_profile.revoked");
        });
        _outbox.Meld(ModuleSlug, gebeurtenis, "device", apparaat, new JsonObject { ["rule_id"] = regelId, ["kind"] = (string?)regel["kind"], ["decided_role"] = rol });
        return (regel, (string)regel["etag"]!);
    }

    /// <summary>E8 "vergeet dit apparaat": alle rijen van dit apparaat in alle tabellen van de module.</summary>
    /// <returns>Het aantal gewiste rijen.</returns>
    public int VergeetApparaat(string apparaatId) => Db.Transactioneel(v => JlDatabase.Voer(v, """
        DELETE FROM learned_rule WHERE apparaat = $a;
        DELETE FROM rule_decision WHERE apparaat = $a;
        DELETE FROM playback_capability WHERE apparaat = $a;
        DELETE FROM playback_outcome WHERE apparaat = $a;
        DELETE FROM outcome_aggregate WHERE apparaat = $a;
        DELETE FROM playback_sessions WHERE apparaat = $a;
        DELETE FROM device_profile WHERE apparaat = $a;
        """, ("$a", ApparaatPseudoniem(apparaatId))));

    /// <summary>Een nieuwe hoofdversie van de client: bevestigde verruimende regels worden <c>te_herbevestigen</c>.</summary>
    private static void ControleerHoofdversie(SqliteConnection v, string apparaat, string clientVersie, long nu)
    {
        var oud = JlDatabase.Scalar(v, "SELECT client_versie FROM device_profile WHERE apparaat = $a", ("$a", apparaat)) as string;
        if (Hoofdversie(oud) is not { } was || Hoofdversie(clientVersie) is not { } wordt || was == wordt)
        {
            return;
        }

        foreach (var r in JlDatabase.Rijen(v, "SELECT id FROM learned_rule WHERE apparaat = $a AND soort = 'enable' AND staat IN ('bevestigd','actief')", ("$a", apparaat)))
        {
            JlDatabase.Voer(v, "UPDATE learned_rule SET staat = 'te_herbevestigen', versie = versie + 1, bijgewerkt = $nu WHERE id = $id", ("$nu", nu), ("$id", r[0]));
            Audit(v, (string)r[0]!, apparaat, "systeem", "systeem", nu, "reconfirm_required", null);
            JlDatabase.Voer(v, "UPDATE device_profile SET advies_versie = advies_versie + 1 WHERE apparaat = $a", ("$a", apparaat));
        }
    }

    internal static string? Hoofdversie(string? versie)
    {
        if (string.IsNullOrEmpty(versie) || versie == Onbekend)
        {
            return null;
        }

        var deel = versie.TrimStart('v', 'V').Split('.')[0];
        return deel.Length is > 0 and <= 9 && deel.All(char.IsAsciiDigit) ? deel : null;
    }

    private static bool AdviesAan(SqliteConnection v, string apparaat)
    {
        var rij = JlDatabase.Rijen(v, "SELECT rol, client_advice FROM device_profile WHERE apparaat = $a", ("$a", apparaat)).FirstOrDefault();
        // Leren voor de serverzijdige correctie (B03-068) mag alleen met de opt-in van een beheerder op een stock-client.
        return rij is not null && (ClientRol.AdviesAan(ClientRol.Bepaal((string?)rij[0]), Convert.ToInt64(rij[1], CultureInfo.InvariantCulture) == 1) || CorrectieAan(v, apparaat));
    }

    private static void Audit(SqliteConnection v, string regel, string apparaat, string rol, string door, long nu, string wat, string? waarom) =>
        JlDatabase.Voer(v, "INSERT INTO rule_decision(regel, apparaat, rol, beslist_door_hmac, wanneer, wat, waarom) VALUES($r, $a, $rol, $d, $nu, $w, $m)",
            ("$r", regel), ("$a", apparaat), ("$rol", rol), ("$d", door), ("$nu", nu), ("$w", wat), ("$m", waarom));

    private static string NieuweRegelId() => "r_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    private static string RegelEtag(long versie) => "\"r" + versie.ToString(CultureInfo.InvariantCulture) + "\"";

    private static JsonObject RegelJson(object?[] r) => new()
    {
        ["rule_id"] = (string)r[0]!,
        ["kind"] = (string)r[1]!,
        ["scope"] = JsonNode.Parse((string)r[2]!),
        ["effect"] = JsonNode.Parse((string)r[3]!),
        ["state"] = (string)r[4]!,
        ["source"] = (string)r[5]!,
        ["evidence_count"] = Convert.ToInt64(r[6], CultureInfo.InvariantCulture),
        ["decided_role"] = r[7] as string,
        ["decided_at"] = r[8] is null ? null : Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[8], CultureInfo.InvariantCulture))),
        ["etag"] = RegelEtag(Convert.ToInt64(r[9], CultureInfo.InvariantCulture)),
    };

    /// <summary>Exportdeel: alle regels zonder beslisser (import zet verruimende regels toch terug naar voorgesteld).</summary>
    private JsonArray ExportRegels() => Db.Met(v => new JsonArray(JlDatabase.Rijen(v, $"SELECT {RegelKolommen}, apparaat FROM learned_rule ORDER BY id").Select(r =>
    {
        var json = RegelJson(r);
        json.Remove("etag");
        json.Remove("decided_role");
        json.Remove("decided_at");
        json["device_id"] = (string)r[10]!;
        return (JsonNode)json;
    }).ToArray()));

    /// <summary>Leest de regels van een import strikt; een effect dat niet bij de soort past, geeft 422.</summary>
    private static List<(string Id, string Apparaat, string Soort, string Scope, string Effect, string Staat, string Bron, int Bewijs)> LeesImportRegels(BodyLezer ouder)
    {
        var lijst = new List<(string, string, string, string, string, string, string, int)>();
        var node = ouder.Node("regels", false);
        if (node is null)
        {
            return lijst;
        }

        if (node is not JsonArray regels || regels.Count > 10_000)
        {
            ouder.Fout("regels", "type", "Verwacht een lijst van hooguit 10 000 regels.");
            return lijst;
        }

        foreach (var item in regels)
        {
            if (item is not JsonObject obj)
            {
                ouder.Fout("regels", "type", "Verwacht een object per regel.");
                continue;
            }

            var l = new BodyLezer(obj);
            var id = l.Tekst("rule_id", true, 34);
            var apparaat = l.Tekst("device_id", true, 34);
            var soort = l.Tekst("kind", true, 16);
            var scope = Combinatie.Lees(l, l.Node("scope", true));
            var effect = soort is Beperkend or Verruimend ? LeesEffect(l, l.Node("effect", true), soort) : null;
            var staat = l.Tekst("state", true, 32);
            var bron = l.Tekst("source", true, 32);
            var bewijs = l.Geheel("evidence_count", false, 0, 1_000_000) ?? 0;
            if (id is null || !IsRegelId(id) || apparaat is null || !IsApparaatId(apparaat))
            {
                l.Fout("rule_id", "formaat", "Verwacht r_ en o_ met 32 hextekens.");
            }

            if (soort is not (Beperkend or Verruimend) || !Staten.Contains(staat) || !Bronnen.Contains(bron))
            {
                l.Fout("kind", "enum", "Onbekende soort, staat of bron.");
            }

            l.Klaar();
            lijst.Add((id!, apparaat!, soort!, scope!, effect!, staat!, bron!, bewijs));
        }

        return lijst;
    }

    /// <summary>Import: verruimende regels altijd terug naar <c>voorgesteld</c> zonder beslissing; beperkende blijven zoals ze waren.</summary>
    private static int ZetImportRegels(SqliteConnection v, List<(string Id, string Apparaat, string Soort, string Scope, string Effect, string Staat, string Bron, int Bewijs)> regels, long nu)
    {
        var teruggezet = 0;
        foreach (var r in regels)
        {
            var verruimend = r.Soort == Verruimend;
            teruggezet += verruimend ? 1 : 0;
            JlDatabase.Voer(v, "DELETE FROM learned_rule WHERE id = $id OR (apparaat = $a AND soort = $k AND scope = $s AND effect = $e)",
                ("$id", r.Id), ("$a", r.Apparaat), ("$k", r.Soort), ("$s", r.Scope), ("$e", r.Effect));
            JlDatabase.Voer(v, "INSERT INTO learned_rule(id, apparaat, soort, scope, effect, staat, bron, bewijs, bijgewerkt) VALUES($id, $a, $k, $s, $e, $st, $b, $n, $nu)",
                ("$id", r.Id), ("$a", r.Apparaat), ("$k", r.Soort), ("$s", r.Scope), ("$e", r.Effect),
                ("$st", verruimend ? "voorgesteld" : r.Staat), ("$b", verruimend ? "import" : r.Bron), ("$n", r.Bewijs), ("$nu", nu));
            Audit(v, r.Id, r.Apparaat, "systeem", "systeem", nu, "import", null);
            JlDatabase.Voer(v, "UPDATE device_profile SET advies_versie = advies_versie + 1 WHERE apparaat = $a", ("$a", r.Apparaat));
        }

        return teruggezet;
    }

    /// <summary>Een effect strikt lezen: beperkend zet alleen uit (deny, opties false, kanaalgrens, extra voorwaarden), verruimend alleen aan.</summary>
    private static string? LeesEffect(BodyLezer ouder, JsonNode? node, string soort)
    {
        if (node is not JsonObject obj)
        {
            ouder.Fout("effect", "type", "Verwacht een object.");
            return null;
        }

        var beperkend = soort == Beperkend;
        var l = new BodyLezer(obj);
        var directPlay = l.Tekst("direct_play", false, 8);
        var voorkeur = l.Tekst("prefer", false, 32);
        var opties = l.Node("options", false);
        var voorwaarden = l.Node("codec_conditions", false);
        l.Klaar();
        var effect = new JsonObject();
        void Fout(string veld) => ouder.Fout("effect." + veld, "richting", beperkend ? "Een beperkende regel mag niets verruimen." : "Een verruimende regel zet alleen iets aan.");
        if (directPlay is not null)
        {
            if (directPlay == (beperkend ? "deny" : "allow"))
            {
                effect["direct_play"] = directPlay;
            }
            else
            {
                Fout("direct_play");
            }
        }

        if (voorkeur is not null)
        {
            if (beperkend && _voorkeuren.Contains(voorkeur))
            {
                effect["prefer"] = voorkeur;
            }
            else
            {
                Fout("prefer");
            }
        }

        if (opties is JsonObject o)
        {
            var ol = new BodyLezer(o);
            var uit = new JsonObject();
            foreach (var naam in _boolOpties)
            {
                if (ol.Bool(naam, false) is { } aan)
                {
                    if (aan == beperkend)
                    {
                        Fout("options." + naam);
                    }
                    else
                    {
                        uit[naam] = aan;
                    }
                }
            }

            if (ol.Geheel("maxAudioChannels", false, 1, 16) is { } kanalen)
            {
                if (beperkend)
                {
                    uit["maxAudioChannels"] = kanalen;
                }
                else
                {
                    Fout("options.maxAudioChannels");
                }
            }

            ol.Klaar();
            if (uit.Count > 0)
            {
                effect["options"] = uit;
            }
        }
        else if (opties is not null)
        {
            ouder.Fout("effect.options", "type", "Verwacht een object.");
        }

        if (voorwaarden is not null)
        {
            if (!beperkend || voorwaarden is not JsonArray lijst || lijst.Count > 16)
            {
                Fout("codec_conditions");
            }
            else
            {
                var schoon = new JsonArray();
                foreach (var c in lijst)
                {
                    var cl = new BodyLezer(c as JsonObject);
                    var voorwaarde = cl.Tekst("Condition", true, 32);
                    var eigenschap = cl.Tekst("Property", true, 64);
                    var waarde = cl.Tekst("Value", true, 128);
                    cl.Klaar();
                    if (!_voorwaarden.Contains(voorwaarde))
                    {
                        Fout("codec_conditions");
                    }

                    schoon.Add(new JsonObject { ["Condition"] = voorwaarde, ["Property"] = eigenschap, ["Value"] = waarde });
                }

                effect["codec_conditions"] = schoon;
            }
        }

        if (effect.Count == 0)
        {
            ouder.Fout("effect", "leeg", "Een regel heeft een effect.");
        }

        return effect.ToJsonString();
    }
}
