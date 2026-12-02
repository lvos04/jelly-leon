using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>Bewijs (Q5), feedback (Q6), onderdrukkingen (Q9) en de precisie per detector (S-G3-14, B03-055).</summary>
internal sealed partial class QualityModule
{
    /// <summary>Na zoveel labels (bevestigd plus onterecht) beslist de precisie van een detector over een verlaging.</summary>
    public const int MinLabels = 20;

    /// <summary>Onder deze precisie (bevestigd gedeeld door bevestigd plus onterecht) zakt een detector naar aanwijzing.</summary>
    public const double MinPrecisie = 0.8;

    public static readonly string[] BereikSoorten = ["bestand", "serie", "bibliotheek"];

    /// <summary>Het bewijs bij een ID (Q5), of null. Alleen vorm en veilige velden; geen pad, titel of ondertiteltekst.</summary>
    public JsonObject? Bewijs(Guid evidenceId) => Db.Met(v =>
    {
        var rij = JlDatabase.Rijen(v, "SELECT finding_id, bewijs, gemaakt FROM qc_findings WHERE bewijs_id = $b AND bewijs IS NOT NULL", ("$b", evidenceId.ToString("D"))).FirstOrDefault();
        if (rij is null)
        {
            return null;
        }

        var uit = (JsonObject)JsonNode.Parse((string)rij[1]!)!;
        uit["evidence_id"] = evidenceId.ToString("D");
        uit["finding_id"] = (string)rij[0]!;
        uit["created_at"] = JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(rij[2], CultureInfo.InvariantCulture)));
        return uit;
    });

    /// <summary>Het item, de bibliotheek en de serie van een bevinding, voor het bereik van feedback; null als ze niet bestaat.</summary>
    public (string Item, string Bibliotheek, string? Serie, string Type)? Herkomst(Guid finding) => Db.Met(v =>
        JlDatabase.Rijen(v, "SELECT item_id, bibliotheek, serie, type FROM qc_findings WHERE finding_id = $f", ("$f", finding.ToString()))
            .Select(r => ((string Item, string Bibliotheek, string? Serie, string Type)?)((string)r[0]!, (string)r[1]!, (string?)r[2], (string)r[3]!)).FirstOrDefault());

    /// <summary>
    /// Legt het oordeel van een beheerder vast. Bevestigd of onterecht, met bereik bestand, serie of bibliotheek (<paramref name="doel"/> is het ID
    /// daarvan). Onterecht maakt een onderdrukkingsregel. Hetzelfde oordeel nog eens is geen tweede label. Geeft het ID van de regel bij onterecht en het ID van een regel die door het intrekken van het laatste onterecht verdween.
    /// </summary>
    public (string? Regel, string? Verwijderd) Beoordeel(Guid finding, string oordeel, string bereik, string doel, Guid gebruiker, DateTimeOffset nu) => Db.Transactioneel<(string? Regel, string? Verwijderd)>(v =>
    {
        var vondst = JlDatabase.Rijen(v, "SELECT type FROM qc_findings WHERE finding_id = $f", ("$f", finding.ToString())).FirstOrDefault()
            ?? throw Fouten.NietGevonden();
        var type = (string)vondst[0]!;
        var tijd = nu.ToUnixTimeSeconds();
        var oud = JlDatabase.Rijen(v, "SELECT uitkomst, bereik FROM qc_feedback WHERE finding_id = $f", ("$f", finding.ToString())).FirstOrDefault();
        var vorig = (string?)oud?[0];
        string? verwijderd = null;
        if (vorig != oordeel)
        {
            JlDatabase.Voer(v, "INSERT OR REPLACE INTO qc_feedback(finding_id, detector, uitkomst, bereik, gebruiker, gemaakt) VALUES($f, $d, $u, $b, $g, $nu)",
                ("$f", finding.ToString()), ("$d", type), ("$u", oordeel), ("$b", bereik), ("$g", gebruiker.ToString("N")), ("$nu", tijd));
            JlDatabase.Voer(v, "INSERT OR IGNORE INTO qc_detector(detector, bevestigd, onterecht, verlaagd, bijgewerkt) VALUES($d, 0, 0, 0, $nu)", ("$d", type), ("$nu", tijd));
            if (vorig is not null)
            {
                JlDatabase.Voer(v, $"UPDATE qc_detector SET {Teller(vorig)} = {Teller(vorig)} - 1 WHERE detector = $d", ("$d", type));
            }

            JlDatabase.Voer(v, $"UPDATE qc_detector SET {Teller(oordeel)} = {Teller(oordeel)} + 1, bijgewerkt = $nu WHERE detector = $d", ("$d", type), ("$nu", tijd));
            JlDatabase.Voer(v, "UPDATE qc_findings SET status = $s, bijgewerkt = $nu WHERE finding_id = $f", ("$s", oordeel), ("$nu", tijd), ("$f", finding.ToString()));
            if (vorig == "onterecht" && oordeel == "bevestigd")
            {
                // Het eerdere "onterecht" is herzien. De regel verdwijnt alleen als hij uit feedback kwam (niet uit Q9 of Q12) en geen ander
                // "onterecht"-label op hetzelfde doel hem nog nodig heeft.
                const string Doel = "CASE $b WHEN 'bestand' THEN f.item_id WHEN 'serie' THEN f.serie ELSE f.bibliotheek END";
                var weg = JlDatabase.Rijen(
                    v,
                    $"SELECT r.regel_id FROM qc_regels r, qc_findings f WHERE f.finding_id = $f AND r.detector = $t AND r.bereik = $b AND r.bron = 'feedback' AND r.doel = {Doel} "
                    + $"AND NOT EXISTS(SELECT 1 FROM qc_feedback fb JOIN qc_findings f2 ON f2.finding_id = fb.finding_id WHERE fb.detector = $t AND fb.uitkomst = 'onterecht' AND fb.bereik = $b AND f2.finding_id <> $f "
                    + "AND (CASE $b WHEN 'bestand' THEN f2.item_id WHEN 'serie' THEN f2.serie ELSE f2.bibliotheek END) = r.doel)",
                    ("$t", type), ("$b", (string)oud![1]!), ("$f", finding.ToString())).FirstOrDefault();
                if (weg is not null)
                {
                    verwijderd = (string)weg[0]!;
                    JlDatabase.Voer(v, "DELETE FROM qc_regels WHERE regel_id = $r", ("$r", verwijderd));
                }
            }

            VerlaagBijLagePrecisie(v, type, tijd);
        }

        if (oordeel != "onterecht")
        {
            return (null, verwijderd);
        }

        JlDatabase.Voer(v, "INSERT OR IGNORE INTO qc_regels(regel_id, bereik, doel, detector, params, gebruiker, gemaakt, bron) VALUES($r, $b, $d, $t, '{}', $g, $nu, 'feedback')",
            ("$r", Guid.NewGuid().ToString("D")), ("$b", bereik), ("$d", doel), ("$t", type), ("$g", gebruiker.ToString("N")), ("$nu", tijd));
        return ((string)JlDatabase.Rijen(v, "SELECT regel_id FROM qc_regels WHERE bereik = $b AND doel = $d AND detector = $t", ("$b", bereik), ("$d", doel), ("$t", type))[0][0]!, verwijderd);
    });

    private static string Teller(string oordeel) => oordeel == "bevestigd" ? "bevestigd" : "onterecht";

    // Na >= 20 labels met precisie < 0,8 zakken de open hoog- en middelbevindingen van de detector naar aanwijzing; terugzetten doet alleen de beheerder.
    private static void VerlaagBijLagePrecisie(Microsoft.Data.Sqlite.SqliteConnection v, string type, long tijd)
    {
        var rij = JlDatabase.Rijen(v, "SELECT bevestigd, onterecht, verlaagd FROM qc_detector WHERE detector = $d", ("$d", type))[0];
        var (b, o, verlaagd) = (Convert.ToInt64(rij[0], CultureInfo.InvariantCulture), Convert.ToInt64(rij[1], CultureInfo.InvariantCulture), Convert.ToInt64(rij[2], CultureInfo.InvariantCulture));
        if (verlaagd == 0 && b + o >= MinLabels && (double)b / (b + o) < MinPrecisie)
        {
            JlDatabase.Voer(v, "UPDATE qc_detector SET verlaagd = 1, verlaagd_op = $nu, bijgewerkt = $nu WHERE detector = $d", ("$nu", tijd), ("$d", type));
            JlDatabase.Voer(
                v,
                "UPDATE qc_findings SET ernst_oorspronkelijk = ernst, ernst = 'aanwijzing', bijgewerkt = $nu WHERE type = $d AND ernst IN ('hoog', 'middel') AND status IN ('open', 'geverifieerd', 'heropend')",
                ("$nu", tijd), ("$d", type));
        }
    }

    /// <summary>De precisie en de verlaging per detector, voor de beheerpagina.</summary>
    public JsonArray Detectoren() => Db.Met(v => new JsonArray([.. JlDatabase.Rijen(v, "SELECT detector, bevestigd, onterecht, verlaagd FROM qc_detector ORDER BY detector").Select(r =>
    {
        var (b, o) = (Convert.ToInt64(r[1], CultureInfo.InvariantCulture), Convert.ToInt64(r[2], CultureInfo.InvariantCulture));
        return (JsonNode)new JsonObject
        {
            ["detector"] = (string)r[0]!, ["confirmed"] = b, ["dismissed"] = o,
            ["precision"] = b + o == 0 ? null : Math.Round((double)b / (b + o), 3), ["lowered"] = Convert.ToInt64(r[3], CultureInfo.InvariantCulture) == 1,
        };
    })]));

    /// <summary>Zet een verlaagde detector terug: de bevindingen krijgen hun oorspronkelijke ernst en de tellers beginnen opnieuw.</summary>
    public bool ZetDetectorTerug(string type, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        var tijd = nu.ToUnixTimeSeconds();
        if (JlDatabase.Getal(v, "SELECT COUNT(*) FROM qc_detector WHERE detector = $d AND verlaagd = 1", ("$d", type)) == 0)
        {
            return false;
        }

        // Alleen wat ná de verlaging op niveau 1 of 1,5 binnenkwam, zonder tweede run, verdwijnt; van die items vervalt alleen de dekking van niveau 1 en 1,5,
        // zodat een nieuwe scan het met verificatie opnieuw vindt. Al het andere (ook niveau 2) krijgt zijn ernst terug; een niet-reproduceerbare blijft een aanwijzing.
        const string Onbevestigd = "type = $d AND ernst_oorspronkelijk IS NOT NULL AND gereproduceerd = 0 AND niveau IN ('1', '1.5') AND status IN ('open', 'heropend') AND COALESCE(reden, '') <> 'not_reproducible' "
            + "AND gemaakt > (SELECT COALESCE(verlaagd_op, bijgewerkt) FROM qc_detector WHERE detector = $d)";
        foreach (var rij in JlDatabase.Rijen(v, "SELECT item_id, niveaus FROM qc_file WHERE item_id IN (SELECT item_id FROM qc_findings WHERE " + Onbevestigd + ")", ("$d", type)))
        {
            var rest = string.Join(',', ((string)rij[1]!).Split(',', StringSplitOptions.RemoveEmptyEntries).Where(n => n is not ("1" or "1.5")));
            JlDatabase.Voer(v, "UPDATE qc_file SET niveaus = $n WHERE item_id = $i", ("$n", rest), ("$i", (string)rij[0]!));
        }

        JlDatabase.Voer(v, "DELETE FROM qc_findings WHERE " + Onbevestigd, ("$d", type));
        JlDatabase.Voer(v, "UPDATE qc_findings SET ernst = ernst_oorspronkelijk, ernst_oorspronkelijk = NULL, bijgewerkt = $nu WHERE type = $d AND ernst_oorspronkelijk IS NOT NULL AND COALESCE(reden, '') <> 'not_reproducible'", ("$nu", tijd), ("$d", type));
        JlDatabase.Voer(v, "UPDATE qc_findings SET ernst_oorspronkelijk = NULL, bijgewerkt = $nu WHERE type = $d AND ernst_oorspronkelijk IS NOT NULL", ("$nu", tijd), ("$d", type));
        JlDatabase.Voer(v, "UPDATE qc_detector SET verlaagd = 0, bevestigd = 0, onterecht = 0, bijgewerkt = $nu WHERE detector = $d", ("$nu", tijd), ("$d", type));
        JlDatabase.Voer(v, "DELETE FROM qc_feedback WHERE detector = $d", ("$d", type));
        return true;
    });

    /// <summary>De onderdrukkingsregels (zonder auteur), oudste eerst.</summary>
    public JsonArray Regels() => Db.Met(v => new JsonArray([.. JlDatabase.Rijen(v, "SELECT regel_id, bereik, doel, detector, params, gemaakt FROM qc_regels ORDER BY gemaakt, regel_id").Select(r => (JsonNode)RegelJson(r))]));

    /// <summary>Maakt een onderdrukkingsregel; dezelfde regel nog eens geeft de bestaande terug.</summary>
    public JsonObject MaakRegel(string bereik, string doel, string detector, JsonObject parameters, Guid gebruiker, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        JlDatabase.Voer(v, "INSERT OR IGNORE INTO qc_regels(regel_id, bereik, doel, detector, params, gebruiker, gemaakt) VALUES($r, $b, $d, $t, $p, $g, $nu)",
            ("$r", Guid.NewGuid().ToString("D")), ("$b", bereik), ("$d", doel), ("$t", detector), ("$p", parameters.ToJsonString()), ("$g", gebruiker.ToString("N")), ("$nu", nu.ToUnixTimeSeconds()));
        JlDatabase.Voer(v, "UPDATE qc_regels SET bron = 'handmatig' WHERE bereik = $b AND doel = $d AND detector = $t", ("$b", bereik), ("$d", doel), ("$t", detector));
        return RegelJson(JlDatabase.Rijen(v, "SELECT regel_id, bereik, doel, detector, params, gemaakt FROM qc_regels WHERE bereik = $b AND doel = $d AND detector = $t", ("$b", bereik), ("$d", doel), ("$t", detector))[0]);
    });

    /// <summary>Draait een onderdrukking terug; de bevindingen komen weer in de lijsten. False als de regel er niet was.</summary>
    public bool VerwijderRegel(Guid regel) => Db.Met(v => JlDatabase.Voer(v, "DELETE FROM qc_regels WHERE regel_id = $r", ("$r", regel.ToString("D"))) > 0);

    private static JsonObject RegelJson(object?[] r) => new()
    {
        ["suppression_id"] = (string)r[0]!,
        ["scope"] = new JsonObject { ["kind"] = (string)r[1]!, ["id"] = (string)r[2]! },
        ["detector"] = (string)r[3]!,
        ["params"] = JsonNode.Parse((string)r[4]!),
        ["created_at"] = JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[5], CultureInfo.InvariantCulture))),
    };

    /// <summary>Ondoorzichtige verwijzing voor een ID in een gebeurtenis (de outbox weigert ruwe GUID's).</summary>
    internal string Opaak(string soort, string id) => "o_" + _geheimen.OpaakId(soort, id);

    /// <summary>Meldt een gebeurtenis van Q6 of Q9 aan de outbox; entiteit en lading dragen alleen ondoorzichtige ID's, nooit een pad of titel.</summary>
    internal void MeldGebeurtenis(string soort, string entiteit, string id, JsonObject lading) =>
        _outbox.Meld(ModuleSlug, soort, entiteit, Opaak(entiteit, id), lading);

    // Export en import (Q12): de regels en de precisietellers gaan mee (zonder auteurs); bevindingen en bewijs blijven van de scan en komen niet mee.
    private JsonArray ExportRegels() => Db.Met(v => new JsonArray([.. JlDatabase.Rijen(v, "SELECT bereik, doel, detector, params FROM qc_regels ORDER BY bereik, doel, detector").Select(r => (JsonNode)new JsonObject
    {
        ["scope"] = new JsonObject { ["kind"] = (string)r[0]!, ["id"] = (string)r[1]! }, ["detector"] = (string)r[2]!, ["params"] = JsonNode.Parse((string)r[3]!),
    })]));

    private List<(string Bereik, string Doel, string Detector, JsonObject Params)> LeesImportRegels(BodyLezer lezer)
    {
        var uit = new List<(string, string, string, JsonObject)>();
        if (lezer.Node("regels", false) is not { } node)
        {
            return uit;
        }

        if (node is not JsonArray lijst || lijst.Count > 1000)
        {
            throw Fouten.Validatie(("regels", "type", "Verwacht hoogstens 1000 onderdrukkingsregels."));
        }

        foreach (var item in lijst)
        {
            var regel = new BodyLezer(item as JsonObject);
            var scope = regel.Node("scope", true) as JsonObject;
            var detector = regel.Tekst("detector", true, 64);
            var parameters = regel.Node("params", true) as JsonObject;
            regel.Klaar();
            var s = new BodyLezer(scope);
            var soort = s.Tekst("kind", true, 16);
            var id = s.Tekst("id", true, 64);
            s.Klaar();
            if (!BereikSoorten.Contains(soort) || !Guid.TryParseExact(id, "N", out _) || !QualityController.Types.Contains(detector) || parameters is null || parameters.Count > 0)
            {
                throw Fouten.Validatie(("regels", "regel", "Elke regel heeft een bereik, een bekende detector, een ID in N-vorm en lege params (parameters worden nog niet toegepast)."));
            }

            uit.Add((soort!, id!, detector!, parameters));
        }

        return uit;
    }

    private void ZetImportRegels(Microsoft.Data.Sqlite.SqliteConnection v, List<(string Bereik, string Doel, string Detector, JsonObject Params)> regels, long tijd)
    {
        foreach (var (bereik, doel, detector, parameters) in regels)
        {
            JlDatabase.Voer(v, "INSERT OR IGNORE INTO qc_regels(regel_id, bereik, doel, detector, params, gebruiker, gemaakt) VALUES($r, $b, $d, $t, $p, 'import', $nu)",
                ("$r", Guid.NewGuid().ToString("D")), ("$b", bereik), ("$d", doel), ("$t", detector), ("$p", parameters.ToJsonString()), ("$nu", tijd));
            JlDatabase.Voer(v, "UPDATE qc_regels SET bron = 'handmatig' WHERE bereik = $b AND doel = $d AND detector = $t", ("$b", bereik), ("$d", doel), ("$t", detector));
        }
    }
}
