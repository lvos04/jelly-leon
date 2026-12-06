using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>Bevindingen met ernst en status, en de dekking per bestand (B03-051, BOUWPLAN F4.5.2 en F4.5.3).</summary>
internal sealed partial class QualityModule
{
    public const int AanvraagLimiet = 50;

    private const string Kolommen = "id, finding_id, item_id, bibliotheek, sleutel, type, categorie, ernst, status, niveau, log_bron, reden, bereiken, metingen, vingerafdruk, runs, gereproduceerd, gemaakt, bijgewerkt, bewijs_id, bewijs, ernst_oorspronkelijk, serie, " + OnderdruktUitdrukking;

    private const string NietOnderdrukt = " AND NOT " + OnderdruktUitdrukking;

    private const string OnderdruktUitdrukking =
        "EXISTS(SELECT 1 FROM qc_regels r WHERE r.detector = qc_findings.type AND ((r.bereik = 'bestand' AND r.doel = qc_findings.item_id) OR (r.bereik = 'serie' AND r.doel = qc_findings.serie)"
        + " OR (r.bereik = 'bibliotheek' AND r.doel = qc_findings.bibliotheek)))";

    private static readonly string[] _niveauVolgorde = ["0", "1", "1.5", "2", "3"];

    /// <summary>
    /// Bewaart de uitkomst van een run voor één item: nieuwe bevindingen erbij, bekende bijwerken, en een open bevinding van een
    /// niveau dat deze run controleerde maar niet meer terugkwam wordt <c>vervallen</c>. Geeft de bevindingen die nog verificatie vragen.
    /// </summary>
    public IReadOnlyList<Bevinding> BewaarUitkomst(Guid item, Guid bibliotheek, string pad, long grootte, long mtime, string? vingerafdruk, string niveau, IReadOnlyList<Bevinding> gevonden, DateTimeOffset nu, JsonObject? klaar = null, Guid? serie = null)
    {
        var tijd = nu.ToUnixTimeSeconds();
        // Niveau 2 en 3 dekken alleen zichzelf: de structuur- en steekproefbevindingen van niveau 1 en 1,5 blijven van hun eigen runs.
        var gedekt = niveau is "2" or "3" ? [niveau] : _niveauVolgorde.TakeWhile(n => n != niveau).Append(niveau).Where(n => n != "0" || niveau == "0").ToArray();
        var itemTekst = item.ToString("N");
        var opgelost = new List<(string Id, long Gemeld)>();
        var heropend = new List<(string Id, long Gemeld, string Niveau, Bevinding B)>();
        var uitkomst = Db.Transactioneel(v =>
        {
            var nieuw = new List<Bevinding>();
            foreach (var b in gevonden)
            {
                var bestaand = JlDatabase.Rijen(v, "SELECT status FROM qc_findings WHERE item_id = $i AND sleutel = $s", ("$i", itemTekst), ("$s", b.Sleutel));
                var bewijs = klaar is null ? null : Detectie.Bewijs(b, klaar, vingerafdruk).ToJsonString();
                if (bestaand.Count == 0)
                {
                    // Een detector die automatisch naar "aanwijzing" is gezakt (precisie < 0,8 na 20 labels) levert geen hoog of middel meer.
                    var verlaagd = b.VraagtVerificatie && JlDatabase.Getal(v, "SELECT COUNT(*) FROM qc_detector WHERE detector = $t AND verlaagd = 1", ("$t", b.Type)) > 0;
                    var finding = Guid.NewGuid().ToString();
                    JlDatabase.Voer(
                        v,
                        "INSERT INTO qc_findings(finding_id, item_id, bibliotheek, sleutel, type, categorie, ernst, status, niveau, log_bron, reden, bereiken, metingen, vingerafdruk, runs, gereproduceerd, gemaakt, bijgewerkt, bewijs_id, bewijs, ernst_oorspronkelijk, serie)"
                        + " VALUES($f, $i, $b, $s, $t, $c, $e, 'open', $n, $l, $r, $br, $m, $v, 1, 0, $nu, $nu, $bi, $bw, $eo, $se)",
                        ("$f", finding), ("$i", itemTekst), ("$b", bibliotheek.ToString("N")), ("$s", b.Sleutel), ("$t", b.Type), ("$c", b.Categorie), ("$e", verlaagd ? "aanwijzing" : b.Ernst),
                        ("$n", b.Niveau), ("$l", b.LogBron), ("$r", b.Reden), ("$br", Bereiken(b)), ("$m", Detectie.Veilig(b.Metingen).ToJsonString()), ("$v", vingerafdruk), ("$nu", tijd),
                        ("$bi", bewijs is null ? null : Detectie.BewijsId(finding).ToString("D")), ("$bw", bewijs), ("$eo", verlaagd ? b.Ernst : null), ("$se", serie?.ToString("N")));
                    if (b.VraagtVerificatie && !verlaagd)
                    {
                        nieuw.Add(b);
                    }
                }
                else
                {
                    // herstel_aangevraagd: nog gezien na een nieuwe scan, dus niet (aantoonbaar) hersteld; er is geen readback (shortcut: tot readback bestaat).
                    var oudeStatus = (string)bestaand[0][0]!;
                    var status = oudeStatus is "vervallen" or "opgelost" or "herstel_aangevraagd" ? "heropend" : oudeStatus;
                    JlDatabase.Voer(
                        v,
                        "UPDATE qc_findings SET status = $st, bereiken = $br, metingen = $m, vingerafdruk = $v, log_bron = $l, bijgewerkt = $nu, bewijs = COALESCE($bw, bewijs),"
                        + " bewijs_id = CASE WHEN $bw IS NULL THEN bewijs_id ELSE COALESCE(bewijs_id, $bi) END, serie = COALESCE($se, serie) WHERE item_id = $i AND sleutel = $s",
                        ("$st", status), ("$br", Bereiken(b)), ("$m", Detectie.Veilig(b.Metingen).ToJsonString()), ("$v", vingerafdruk), ("$l", b.LogBron), ("$nu", tijd), ("$i", itemTekst), ("$s", b.Sleutel),
                        ("$bw", bewijs), ("$bi", Guid.NewGuid().ToString("D")), ("$se", serie?.ToString("N")));

                    // Eerder gemeld en op de Hub al opgelost (even aantal events): een heropende bevinding krijgt weer een detected, tenzij onderdrukt.
                    var rij = JlDatabase.Rijen(v, $"SELECT finding_id, gemeld, niveau, ernst, {OnderdruktUitdrukking} FROM qc_findings WHERE item_id = $i AND sleutel = $s", ("$i", itemTekst), ("$s", b.Sleutel))[0];
                    var gemeld = Convert.ToInt64(rij[1], CultureInfo.InvariantCulture);
                    if (oudeStatus is "vervallen" or "opgelost" && gemeld > 0 && gemeld % 2 == 0 && (string)rij[3]! is "hoog" or "middel" && Convert.ToInt64(rij[4], CultureInfo.InvariantCulture) == 0)
                    {
                        heropend.Add(((string)rij[0]!, gemeld, (string)rij[2]!, b));
                    }
                }
            }

            var gezien = gevonden.Select(b => b.Sleutel).ToHashSet(StringComparer.Ordinal);
            foreach (var rij in JlDatabase.Rijen(v, "SELECT sleutel, niveau, finding_id, gemeld FROM qc_findings WHERE item_id = $i AND status IN ('open', 'geverifieerd', 'heropend', 'herstel_aangevraagd')", ("$i", itemTekst)))
            {
                if (!gezien.Contains((string)rij[0]!) && gedekt.Contains((string)rij[1]!))
                {
                    opgelost.Add(((string)rij[2]!, Convert.ToInt64(rij[3], CultureInfo.InvariantCulture)));
                    JlDatabase.Voer(v, "UPDATE qc_findings SET status = 'vervallen', bijgewerkt = $nu WHERE item_id = $i AND sleutel = $s", ("$nu", tijd), ("$i", itemTekst), ("$s", (string)rij[0]!));
                }
            }

            // Veranderde het bestand (grootte of mtime) sinds de vorige run, dan geldt het oude niveau niet meer.
            var oud = JlDatabase.Rijen(v, "SELECT niveaus FROM qc_file WHERE item_id = $i AND grootte = $g AND mtime = $m", ("$i", itemTekst), ("$g", grootte), ("$m", mtime));
            var niveaus = (oud.Count == 0 ? Array.Empty<string>() : ((string)oud[0][0]!).Split(',', StringSplitOptions.RemoveEmptyEntries)).Append(niveau).Distinct(StringComparer.Ordinal)
                .OrderBy(n => Array.IndexOf(_niveauVolgorde, n)).ToArray();
            JlDatabase.Voer(
                v,
                "INSERT OR REPLACE INTO qc_file(item_id, pad_sleutel, grootte, mtime, vingerafdruk, niveaus, laatst) VALUES($i, $p, $g, $m, $v, $n, $nu)",
                ("$i", itemTekst), ("$p", PadSleutel(pad)), ("$g", grootte), ("$m", mtime), ("$v", vingerafdruk), ("$n", string.Join(',', niveaus)), ("$nu", tijd));
            return (IReadOnlyList<Bevinding>)nieuw;
        });

        // Na de transactie: de outbox is een eigen database. Dezelfde bevinding op hetzelfde moment meldt één keer (stabiel event-ID).
        MeldResolved(opgelost, tijd, "rescan");
        foreach (var (id, gemeld, niv, b) in heropend)
        {
            MeldDetected(id, gemeld, BevindingEventLading(Opaak("quality_finding", id), b, niv));
        }

        return uitkomst;
    }

    /// <summary>Een mislukte of onbepaalbare pas: alleen de bevinding "niet te controleren" erbij, de rest blijft staan.</summary>
    public void BewaarOnbekend(Guid item, Guid bibliotheek, Bevinding onbekend, DateTimeOffset nu) => Db.Met(v => JlDatabase.Voer(
        v,
        "INSERT INTO qc_findings(finding_id, item_id, bibliotheek, sleutel, type, categorie, ernst, status, niveau, log_bron, reden, bereiken, metingen, vingerafdruk, runs, gereproduceerd, gemaakt, bijgewerkt)"
        + " VALUES($f, $i, $b, $s, $t, $c, $e, 'open', $n, NULL, $r, '[]', '{}', NULL, 1, 0, $nu, $nu)"
        + " ON CONFLICT(item_id, sleutel) DO UPDATE SET bijgewerkt = $nu, status = CASE WHEN status IN ('vervallen', 'opgelost') THEN 'heropend' ELSE status END",
        ("$f", Guid.NewGuid().ToString()), ("$i", item.ToString("N")), ("$b", bibliotheek.ToString("N")), ("$s", onbekend.Sleutel), ("$t", onbekend.Type), ("$c", onbekend.Categorie),
        ("$n", onbekend.Niveau), ("$r", onbekend.Reden), ("$e", onbekend.Ernst), ("$nu", nu.ToUnixTimeSeconds())));

    /// <summary>De uitkomst van de tweede run: teruggekomen is <c>geverifieerd</c>, anders een aanwijzing met reden <c>not_reproducible</c>.</summary>
    public void Verifieer(Guid item, Bevinding eerste, bool teruggekomen, DateTimeOffset nu)
    {
        var itemTekst = item.ToString("N");
        var tijd = nu.ToUnixTimeSeconds();
        var nieuwGeverifieerd = Db.Transactioneel(v =>
        {
            if (teruggekomen)
            {
                var voor = JlDatabase.Rijen(v, $"SELECT finding_id, status, niveau, gemeld, {OnderdruktUitdrukking} FROM qc_findings WHERE item_id = $i AND sleutel = $s", ("$i", itemTekst), ("$s", eerste.Sleutel)).FirstOrDefault();
                JlDatabase.Voer(v, "UPDATE qc_findings SET status = CASE WHEN status = 'open' THEN 'geverifieerd' ELSE status END, runs = 2, gereproduceerd = 1, bijgewerkt = $nu WHERE item_id = $i AND sleutel = $s", ("$nu", tijd), ("$i", itemTekst), ("$s", eerste.Sleutel));
                // Een onderdrukte bevinding bestaat voor de Hub niet: geen detected, dus ook geen vals incident.
                return voor is not null && (string)voor[1]! == "open" && Convert.ToInt64(voor[4], CultureInfo.InvariantCulture) == 0 ? ((string)voor[0]!, (string)voor[2]!, Convert.ToInt64(voor[3], CultureInfo.InvariantCulture)) : ((string, string, long)?)null;
            }

            var nieuweSleutel = eerste.Type + ":not_reproducible";
            JlDatabase.Voer(v, "DELETE FROM qc_findings WHERE item_id = $i AND sleutel = $n", ("$i", itemTekst), ("$n", nieuweSleutel));
            JlDatabase.Voer(v, "UPDATE qc_findings SET ernst = 'aanwijzing', reden = 'not_reproducible', sleutel = $n, runs = 2, gereproduceerd = 0, bijgewerkt = $nu WHERE item_id = $i AND sleutel = $s", ("$n", nieuweSleutel), ("$nu", tijd), ("$i", itemTekst), ("$s", eerste.Sleutel));
            return ((string, string, long)?)null;
        });

        // Alleen een bevestigde bevinding van ernst hoog of middel gaat naar de Hub ("na verificatie").
        if (nieuwGeverifieerd is var (findingId, niveau, gemeld) && eerste.VraagtVerificatie)
        {
            MeldDetected(findingId, gemeld, BevindingEventLading(Opaak("quality_finding", findingId), eerste, niveau));
        }
    }

    /// <summary>Het bestand is weg of vervangen: alle open bevindingen vervallen en de dekking is leeg.</summary>
    public void Vervallen(Guid item, DateTimeOffset nu)
    {
        var itemTekst = item.ToString("N");
        var opgelost = new List<(string Id, long Gemeld)>();
        Db.Transactioneel(v =>
        {
            foreach (var rij in JlDatabase.Rijen(v, "SELECT finding_id, gemeld FROM qc_findings WHERE item_id = $i AND status IN ('open', 'geverifieerd', 'heropend', 'herstel_aangevraagd')", ("$i", itemTekst)))
            {
                opgelost.Add(((string)rij[0]!, Convert.ToInt64(rij[1], CultureInfo.InvariantCulture)));
            }

            JlDatabase.Voer(v, "UPDATE qc_findings SET status = 'vervallen', bijgewerkt = $nu WHERE item_id = $i AND status IN ('open', 'geverifieerd', 'heropend', 'herstel_aangevraagd')", ("$nu", nu.ToUnixTimeSeconds()), ("$i", itemTekst));
            JlDatabase.Voer(v, "DELETE FROM qc_checkpoint WHERE item_id = $i", ("$i", itemTekst));
            return JlDatabase.Voer(v, "DELETE FROM qc_file WHERE item_id = $i", ("$i", itemTekst));
        });

        MeldResolved(opgelost, nu.ToUnixTimeSeconds(), "file_removed");
    }

    /// <summary>Meldt detected (versie = aantal eerdere events plus 1) en onthoudt dat het incident op de Hub open staat.</summary>
    private void MeldDetected(string findingId, long gemeld, JsonObject lading)
    {
        MeldBevindingEvent("media.quality_finding.detected", findingId, (gemeld + 1).ToString(CultureInfo.InvariantCulture), lading);
        Db.Met(v => JlDatabase.Voer(v, "UPDATE qc_findings SET gemeld = $g WHERE finding_id = $f", ("$g", gemeld + 1), ("$f", findingId)));
    }

    /// <summary>Meldt resolved alleen voor bevindingen waarvan de laatste melding een detected was.</summary>
    private void MeldResolved(IEnumerable<(string Id, long Gemeld)> bevindingen, long tijd, string hoe)
    {
        foreach (var (id, gemeld) in bevindingen.Where(b => b.Gemeld % 2 == 1))
        {
            MeldBevindingEvent("media.quality_finding.resolved", id, tijd.ToString(CultureInfo.InvariantCulture), new JsonObject { ["finding_id"] = Opaak("quality_finding", id), ["how"] = hoe });
            Db.Met(v => JlDatabase.Voer(v, "UPDATE qc_findings SET gemeld = $g WHERE finding_id = $f", ("$g", gemeld + 1), ("$f", id)));
        }
    }

    /// <summary>
    /// Het checkpoint van een lopende volledige controle (niveau 2): het begin van het volgende brok, grootte, mtime en vingerafdruk van het
    /// bestand en de ruwe feiten van de brokken tot nu toe (JSON-array). Alleen item-ID en padhash; nooit een pad.
    /// </summary>
    public void BewaarCheckpoint(Guid item, string pad, long grootte, long mtime, string vingerafdruk, double van, JsonArray brokken, DateTimeOffset nu) => Db.Met(v => JlDatabase.Voer(
        v,
        "INSERT OR REPLACE INTO qc_checkpoint(item_id, pad_sleutel, grootte, mtime, vingerafdruk, van, brokken, bijgewerkt) VALUES($i, $p, $g, $m, $v, $van, $b, $nu)",
        ("$i", item.ToString("N")), ("$p", PadSleutel(pad)), ("$g", grootte), ("$m", mtime), ("$v", vingerafdruk), ("$van", van), ("$b", brokken.ToJsonString()), ("$nu", nu.ToUnixTimeSeconds())));

    /// <summary>Het checkpoint van een item, of null; <paramref name="pad"/> moet bij het checkpoint horen (zelfde padhash).</summary>
    public (long Grootte, long Mtime, string Vingerafdruk, double Van, JsonArray Brokken)? Checkpoint(Guid item, string pad) => Db.Met(v =>
        JlDatabase.Rijen(v, "SELECT grootte, mtime, vingerafdruk, van, brokken FROM qc_checkpoint WHERE item_id = $i AND pad_sleutel = $p", ("$i", item.ToString("N")), ("$p", PadSleutel(pad)))
            .Select(r => ((long Grootte, long Mtime, string Vingerafdruk, double Van, JsonArray Brokken)?)(Convert.ToInt64(r[0], CultureInfo.InvariantCulture), Convert.ToInt64(r[1], CultureInfo.InvariantCulture),
                (string)r[2]!, Convert.ToDouble(r[3], CultureInfo.InvariantCulture), JsonNode.Parse((string)r[4]!)!.AsArray()))
            .FirstOrDefault());

    /// <summary>Verwijdert het checkpoint van een item (klaar, mislukt of vervallen).</summary>
    public void WisCheckpoint(Guid item) => Db.Met(v => JlDatabase.Voer(v, "DELETE FROM qc_checkpoint WHERE item_id = $i", ("$i", item.ToString("N"))));

    /// <summary>De items met een open checkpoint (na een herstart opnieuw in de rij).</summary>
    public IReadOnlyList<Guid> Checkpoints() => Db.Met(v =>
        (IReadOnlyList<Guid>)[.. JlDatabase.Rijen(v, "SELECT item_id FROM qc_checkpoint ORDER BY bijgewerkt").Select(r => Guid.ParseExact((string)r[0]!, "N"))]);

    /// <summary>Is dit pad al op dit niveau (of hoger) gecontroleerd met dezelfde grootte en mtime?</summary>
    public bool Gecontroleerd(string pad, long grootte, long mtime, string niveau) => Db.Met(v =>
        JlDatabase.Rijen(v, "SELECT niveaus FROM qc_file WHERE pad_sleutel = $p AND grootte = $g AND mtime = $m", ("$p", PadSleutel(pad)), ("$g", grootte), ("$m", mtime))
            .Any(r => ((string)r[0]!).Split(',').Any(n => (n != "3" || niveau == "3") && Array.IndexOf(_niveauVolgorde, n) >= Array.IndexOf(_niveauVolgorde, niveau))));

    /// <summary>De dekking van één item: welke niveaus gelopen hebben, wanneer, en het label (nooit "volledig" voor een steekproef).</summary>
    public JsonObject Dekking(Guid item) => Db.Met(v =>
    {
        var rij = JlDatabase.Rijen(v, "SELECT niveaus, laatst FROM qc_file WHERE item_id = $i", ("$i", item.ToString("N"))).FirstOrDefault();
        var niveaus = rij is null ? Array.Empty<string>() : ((string)rij[0]!).Split(',', StringSplitOptions.RemoveEmptyEntries);
        return new JsonObject
        {
            ["level0"] = niveaus.Contains("0"),
            ["level1"] = niveaus.Contains("1"),
            ["level1_5"] = niveaus.Contains("1.5"),
            ["level2"] = niveaus.Contains("2"),
            ["level3"] = niveaus.Contains("3"),
            ["label"] = Detectie.Label(niveaus),
            ["last_checked_at"] = rij is null ? null : JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(rij[1], CultureInfo.InvariantCulture))),
        };
    });

    /// <summary>Alle bevindingen van één item, oudste eerst.</summary>
    public JsonArray BevindingenVan(Guid item) => Db.Met(v =>
        new JsonArray([.. JlDatabase.Rijen(v, $"SELECT {Kolommen} FROM qc_findings WHERE item_id = $i{NietOnderdrukt} ORDER BY id", ("$i", item.ToString("N"))).Select(r => (JsonNode)Json(r))]));

    /// <summary>Eén bevinding, of null.</summary>
    public JsonObject? VindBevinding(Guid finding) => Db.Met(v =>
        JlDatabase.Rijen(v, $"SELECT {Kolommen} FROM qc_findings WHERE finding_id = $f", ("$f", finding.ToString())).Select(Json).FirstOrDefault());

    /// <summary>Een pagina bevindingen (<paramref name="na"/> is het laatste ID van de vorige pagina); null-filters tellen niet.</summary>
    public (JsonArray Items, string? Volgende) Lijst(string? ernst, string? type, string? status, string? categorie, Guid? bibliotheek, long na, int limiet, bool metOnderdrukte = false) => Db.Met(v =>
    {
        var rijen = JlDatabase.Rijen(
            v,
            $"SELECT {Kolommen} FROM qc_findings WHERE id > $na AND ($e IS NULL OR ernst = $e) AND ($t IS NULL OR type = $t) AND ($s IS NULL OR status = $s)"
            + " AND ($c IS NULL OR categorie = $c) AND ($b IS NULL OR bibliotheek = $b)"
            + (metOnderdrukte ? string.Empty : NietOnderdrukt) + " ORDER BY id LIMIT $l",
            ("$na", na), ("$e", ernst), ("$t", type), ("$s", status), ("$c", categorie), ("$b", bibliotheek?.ToString("N")), ("$l", limiet + 1));
        var pagina = rijen.Take(limiet).ToList();
        return (new JsonArray([.. pagina.Select(r => (JsonNode)Json(r))]), rijen.Count > limiet ? Convert.ToInt64(pagina[^1][0], CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture) : null);
    });

    /// <summary>Telt een handmatige aanvraag; gooit niet: de aanroeper beslist met <see cref="AanvragenSinds"/>.</summary>
    public void NieuweAanvraag(DateTimeOffset nu) => Db.Met(v =>
    {
        JlDatabase.Voer(v, "DELETE FROM qc_aanvragen WHERE gemaakt < $g", ("$g", nu.ToUnixTimeSeconds() - 86400));
        JlDatabase.Voer(v, "INSERT INTO qc_aanvragen(gemaakt) VALUES($nu)", ("$nu", nu.ToUnixTimeSeconds()));
    });

    /// <summary>Het aantal handmatige aanvragen in het laatste uur en het moment van de oudste.</summary>
    public (long Aantal, DateTimeOffset? Oudste) AanvragenSinds(DateTimeOffset nu) => Db.Met<(long Aantal, DateTimeOffset? Oudste)>(v =>
    {
        var grens = nu.ToUnixTimeSeconds() - 3600;
        var oudste = JlDatabase.Scalar(v, "SELECT MIN(gemaakt) FROM qc_aanvragen WHERE gemaakt > $g", ("$g", grens));
        return (JlDatabase.Getal(v, "SELECT COUNT(*) FROM qc_aanvragen WHERE gemaakt > $g", ("$g", grens)),
            oudste is null ? null : DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(oudste, CultureInfo.InvariantCulture)));
    });

    private static string PadSleutel(string pad) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(pad)));

    // Bij decode_error is alleen het eerste bereik tot op het pakket gelokaliseerd (niveau 2); bij audio alle bereiken.
    private static string Bereiken(Bevinding b) => new JsonArray([.. b.Bereiken.Select((r, i) => (JsonNode)new JsonObject
    {
        ["start_s"] = r.Van, ["end_s"] = r.Tot, ["localized"] = b.Gelokaliseerd && (i == 0 || b.Type != "decode_error"),
    })]).ToJsonString();

    private static JsonObject Json(object?[] r)
    {
        var bijgewerkt = DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[18], CultureInfo.InvariantCulture));
        var id = (string)r[1]!;
        var ernst = (string)r[7]!;
        var status = (string)r[8]!;
        return new JsonObject
        {
            ["finding_id"] = id,
            ["item_id"] = (string)r[2]!,
            ["type"] = (string)r[5]!,
            ["category"] = (string)r[6]!,
            ["severity"] = ernst,
            ["status"] = status,
            ["coverage_level"] = (string)r[9]!,
            ["ranges"] = JsonNode.Parse((string)r[12]!),
            ["measurements"] = JsonNode.Parse((string)r[13]!),
            ["log_source"] = (string?)r[10],
            ["reason_code"] = (string?)r[11],
            ["detector"] = new JsonObject { ["name"] = "quality." + ((string)r[9]! switch { "0" => "inventory", "1" => "structure", "2" => "full", "3" => "subtitles", _ => "sample" }), ["version"] = Detectie.Versie, ["thresholds"] = Detectie.Drempels() },
            ["evidence_id"] = (string?)r[19],
            ["severity_original"] = (string?)r[21],
            ["suppressed"] = Convert.ToInt64(r[23], CultureInfo.InvariantCulture) == 1,
            ["verification"] = new JsonObject { ["reproduced"] = Convert.ToInt64(r[16], CultureInfo.InvariantCulture) == 1, ["runs"] = Convert.ToInt64(r[15], CultureInfo.InvariantCulture), ["last_run_at"] = JlOutbox.Iso(bijgewerkt) },
            ["file"] = new JsonObject { ["fingerprint"] = (string?)r[14] },
            ["created_at"] = JlOutbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[17], CultureInfo.InvariantCulture))),
            ["updated_at"] = JlOutbox.Iso(bijgewerkt),
            ["etag"] = "\"" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{id}|{ernst}|{status}|{bijgewerkt.ToUnixTimeSeconds()}")))[..16] + "\"",
        };
    }
}
