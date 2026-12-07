using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Storage;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>Eén indexregel: een cue van een bestaand ondertitelspoor met zijn stabiele spoorsleutel (B03-008).</summary>
internal readonly record struct SceneCue(string TrackKey, string? Taal, long VanMs, long TotMs, string Tekst);

/// <summary>
/// De scèneindex van B03-008 (S-G4-49) in subtitles.db: alleen de tekst van bestaande ondertitelsporen met tijdcode per
/// item. Geen spraakherkenning en geen embeddings (BG-06, P5). Raakt geen Jellyfin-tabel en geen kijkgeschiedenis.
/// </summary>
internal sealed partial class SubtitlesModule
{
    // B03-008 (S-G4-49): additief; scene_item onthoudt per item de vingerafdruk van de bronnen (ook "0 cues": geen tekstspoor).
    private const string ScenesSchema = """
        CREATE TABLE scene_item(item TEXT PRIMARY KEY, vingerafdruk TEXT NOT NULL, cues INTEGER NOT NULL, gemeten INTEGER NOT NULL);
        CREATE TABLE scene_cue(item TEXT NOT NULL, track_key TEXT NOT NULL, taal TEXT, van_ms INTEGER NOT NULL, tot_ms INTEGER NOT NULL,
            tekst TEXT NOT NULL, norm TEXT NOT NULL);
        CREATE INDEX scene_cue_item ON scene_cue(item, van_ms);
        """;

    /// <summary>Zoektekst en cuetekst op dezelfde manier: kleine letters, zonder accenten, witruimte samengevoegd.</summary>
    internal static string Norm(string tekst)
    {
        var uit = new StringBuilder(tekst.Length);
        var spatie = false;
        foreach (var teken in tekst.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(teken) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(teken))
            {
                spatie = uit.Length > 0;
                continue;
            }

            if (spatie)
            {
                uit.Append(' ');
                spatie = false;
            }

            uit.Append(char.ToLowerInvariant(teken));
        }

        return uit.ToString();
    }

    /// <summary>De vingerafdruk waarmee het item het laatst geïndexeerd is, of null.</summary>
    internal string? SceneVingerafdruk(Guid item) => Db.Met(v =>
        JlDatabase.Scalar(v, "SELECT vingerafdruk FROM scene_item WHERE item = $i", ("$i", item.ToString("N"))) as string);

    /// <summary>Vervangt de cues van één item in één transactie (ook bij 0 cues: dan is er geen tekstspoor).</summary>
    internal void BewaarScenes(Guid item, string vingerafdruk, IReadOnlyList<SceneCue> cues, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        var id = item.ToString("N");
        JlDatabase.Voer(v, "DELETE FROM scene_cue WHERE item = $i", ("$i", id));
        JlDatabase.Voer(v, "INSERT INTO scene_item(item, vingerafdruk, cues, gemeten) VALUES($i, $v, $c, $t) "
            + "ON CONFLICT(item) DO UPDATE SET vingerafdruk = $v, cues = $c, gemeten = $t",
            ("$i", id), ("$v", vingerafdruk), ("$c", cues.Count), ("$t", nu.ToUnixTimeSeconds()));
        foreach (var cue in cues)
        {
            JlDatabase.Voer(v, "INSERT INTO scene_cue(item, track_key, taal, van_ms, tot_ms, tekst, norm) VALUES($i, $k, $l, $van, $tot, $x, $n)",
                ("$i", id), ("$k", cue.TrackKey), ("$l", cue.Taal), ("$van", cue.VanMs), ("$tot", cue.TotMs), ("$x", cue.Tekst), ("$n", Norm(cue.Tekst)));
        }
    });

    /// <summary>Markeert een ongewijzigd item als gezien in deze ronde (anders ruimt <see cref="RuimScenesOp"/> het op).</summary>
    internal void RaakScene(Guid item, DateTimeOffset nu) => Db.Met(v =>
        JlDatabase.Voer(v, "UPDATE scene_item SET gemeten = $t WHERE item = $i", ("$i", item.ToString("N")), ("$t", nu.ToUnixTimeSeconds())));

    /// <summary>Haalt na een volledige ronde de items weg die niet meer in de bibliotheek staan.</summary>
    internal int RuimScenesOp(DateTimeOffset begin) => Db.Transactioneel(v =>
    {
        var t = begin.ToUnixTimeSeconds();
        JlDatabase.Voer(v, "DELETE FROM scene_cue WHERE item IN (SELECT item FROM scene_item WHERE gemeten < $t)", ("$t", t));
        return JlDatabase.Voer(v, "DELETE FROM scene_item WHERE gemeten < $t", ("$t", t));
    });

    /// <summary>Per geïndexeerd item het aantal cues met de (genormaliseerde) zoektekst; nog zonder rechtencontrole.</summary>
    internal IReadOnlyList<(Guid Item, int Treffers)> SceneTreffers(string norm) => Db.Met(v =>
        JlDatabase.Rijen(v, "SELECT item, COUNT(*) FROM scene_cue WHERE norm LIKE $p ESCAPE '\\' GROUP BY item ORDER BY item", ("$p", Patroon(norm)))
            .Select(r => (Guid.ParseExact((string)r[0]!, "N"), Convert.ToInt32(r[1], CultureInfo.InvariantCulture))).ToList());

    /// <summary>De cues van één item op tijd, optioneel alleen die met de zoektekst.</summary>
    internal IReadOnlyList<SceneCue> SceneCues(Guid item, string? norm, int start, int limit) => Db.Met(v =>
        JlDatabase.Rijen(v, "SELECT track_key, taal, van_ms, tot_ms, tekst FROM scene_cue WHERE item = $i AND ($p IS NULL OR norm LIKE $p ESCAPE '\\') "
            + "ORDER BY van_ms, track_key, rowid LIMIT $l OFFSET $o",
            ("$i", item.ToString("N")), ("$p", norm is null ? null : Patroon(norm)), ("$l", limit), ("$o", start))
            .Select(r => new SceneCue((string)r[0]!, r[1] as string, Convert.ToInt64(r[2], CultureInfo.InvariantCulture),
                Convert.ToInt64(r[3], CultureInfo.InvariantCulture), (string)r[4]!)).ToList());

    /// <summary>Het aantal geïndexeerde cues van een item, of null als het item nog niet geïndexeerd is.</summary>
    internal int? SceneAantal(Guid item) => Db.Met(v =>
        JlDatabase.Scalar(v, "SELECT cues FROM scene_item WHERE item = $i", ("$i", item.ToString("N"))) is { } n
            ? Convert.ToInt32(n, CultureInfo.InvariantCulture) : (int?)null);

    /// <summary>Een LIKE-patroon "bevat", met %, _ en \ als gewone tekens.</summary>
    private static string Patroon(string norm) =>
        "%" + norm.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";

    /// <summary>Een cue als JSON voor de routes.</summary>
    internal static JsonObject Toon(SceneCue cue) => new()
    {
        ["track_key"] = cue.TrackKey,
        ["language"] = cue.Taal,
        ["start_ms"] = cue.VanMs,
        ["end_ms"] = cue.TotMs,
        ["text"] = cue.Tekst,
    };
}
