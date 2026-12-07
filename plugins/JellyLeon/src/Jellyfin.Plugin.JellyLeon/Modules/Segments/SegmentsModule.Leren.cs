using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Segments.Audio;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments;

/// <summary>
/// Leren van bevestigde correcties (S-G4-40, B03-075, BOUWPLAN F6.3.7): doorgeven per variant, voorkennis per serie, lokale
/// kalibratie per bibliotheek met versie, holdout en terugrol, heranalyse (routes 10 en 11) en kwaliteitscijfers (route 13).
/// Gezag: mens (<c>manual</c>/<c>confirmed</c>) &gt; <c>propagated</c> &gt; afgeleid. Automatiek overschrijft nooit een menselijk
/// vak; een botsing wordt een reviewitem. Alleen correcties van editors leren; meldingen van kijkers nooit.
/// </summary>
internal sealed partial class SegmentsModule
{
    /// <summary>Minimale uitlijningszekerheid voor directe toepassing bij <c>apply_high_confidence</c>.</summary>
    internal const double ZekerheidToepassen = .9;

    private const string LeerSchema = """
        CREATE TABLE voorstellen(item TEXT NOT NULL, soort TEXT NOT NULL, vak TEXT NOT NULL, bron TEXT NOT NULL, gemaakt INTEGER NOT NULL,
            PRIMARY KEY(item, soort, vak));
        CREATE TABLE analysejobs(id TEXT PRIMARY KEY, bereik TEXT NOT NULL, library TEXT NOT NULL, modus TEXT NOT NULL, stand TEXT NOT NULL,
            reden TEXT, klaar INTEGER NOT NULL, totaal INTEGER NOT NULL, fouten TEXT NOT NULL, gemaakt INTEGER NOT NULL);
        CREATE TABLE kalibratie(library TEXT NOT NULL, versie INTEGER NOT NULL, gewichten TEXT NOT NULL, holdout TEXT NOT NULL,
            actief INTEGER NOT NULL, gemaakt INTEGER NOT NULL, PRIMARY KEY(library, versie));
        CREATE TABLE leertellers(naam TEXT PRIMARY KEY, aantal INTEGER NOT NULL);
        """;

    /// <summary>De uitkomst van het doorgeven van één bevestigde grens.</summary>
    internal sealed record Doorgifte(string Modus, int Voorgesteld, int Toegepast, int Conflicten);

    /// <summary>Het bereik van een heranalyse (route 10), door de route uit de bibliotheek opgelost.</summary>
    internal sealed record Analysebereik(string Soort, Guid Id, Guid Bibliotheek, Guid? Serie, int? Seizoen, Guid? Item);

    /// <summary>Eén heranalysetaak (route 11).</summary>
    internal sealed record Analysetaak(Guid Id, Analysebereik Bereik, string Modus, string Stand, string? Reden, int Klaar, int Totaal, string[] Fouten);

    /// <summary>De uitkomst van een kalibratiepoging. <paramref name="Basis"/> en <paramref name="Nieuw"/> zijn Brier-scores op de holdout; null = niet gemeten.</summary>
    internal sealed record Kalibratie(long? Versie, bool Actief, string Reden, int HoldoutN, double? Basis, double? Nieuw, int Schendingen);

    /// <summary>De doorgeefstand voor het antwoord van route 2: <c>off</c> zonder leren, anders <c>propose</c> of <c>apply</c>.</summary>
    private string DoorgeefModus => _schakelaars.SegmentLeren switch
    {
        (_, false) or ("off", _) => "off",
        ("apply_high_confidence", _) => "apply",
        _ => "propose",
    };

    private static long Overlap(long a0, long a1, long b0, long b1) => Math.Max(0, Math.Min(a1, b1) - Math.Max(a0, b0));

    /// <summary>
    /// Regels van F6.3.4 voor een doorgerekende grens, vóór hij voorstel of segment wordt: binnen de mediaduur, een Outro eindigt
    /// <c>OutroEofGuardSeconds</c> voor het einde, en een overslaanbaar vak (alles behalve Preview) eindigt minstens
    /// <c>PostCreditGuardSeconds</c> vóór een beschermde scène. Begint het vak in die marge of in de scène, dan vervalt het.
    /// Grenzen op 10 ms naar binnen. Geeft null als het vak daarna een regel van <see cref="SegmentItem.Veilig"/> schendt.
    /// </summary>
    internal static (Tijdvak? Vak, bool Bewaakt) Bewaak(SegmentItem item, Tijdvak vak, double eofGuard = Beeld.Aftiteling.OutroEofGuardSeconds)
    {
        const long Tick10ms = TimeSpan.TicksPerSecond / 100;
        var marge = (long)(Beeld.Aftiteling.PostCreditGuardSeconds * TimeSpan.TicksPerSecond);
        var start = Math.Max(0, vak.Start);
        var einde = Math.Min(item.Duur, vak.Einde);
        if (vak.Type == MediaSegmentType.Outro)
        {
            einde = Math.Min(einde, item.Duur - (long)(eofGuard * TimeSpan.TicksPerSecond));
        }

        var bewaakt = false;
        if (vak.Type != MediaSegmentType.Preview)
        {
            foreach (var b in (item.Beschermd ?? []).OrderBy(b => b[0]))
            {
                if (start >= b[1] || einde <= b[0] - marge)
                {
                    continue;
                }

                if (start >= b[0] - marge)
                {
                    return (null, true);
                }

                einde = b[0] - marge;
                bewaakt = true;
            }
        }

        start = (start + Tick10ms - 1) / Tick10ms * Tick10ms;
        einde = einde / Tick10ms * Tick10ms;
        var uit = vak with { Start = start, Einde = einde };
        return (start < einde && item.Veilig([uit]) ? uit : null, bewaakt);
    }

    /// <summary>
    /// Geeft een menselijke grens (<paramref name="referentie"/> op <paramref name="bron"/>) door aan de andere afleveringen van
    /// dezelfde variant. Een intro of aftiteling met audio in de featurecache (<paramref name="audio"/>) gaat via de
    /// referentie-audio-uitlijning: het bevestigde vak wordt over de hele duur van elke andere aflevering van hetzelfde seizoen
    /// gezocht, los van de gedetecteerde families; haalt geen plek <see cref="ReferentieUitlijning.MinOvereenkomst"/>, dan
    /// krijgt die aflevering niets. Zonder audio (of voor een ander type) volgt de doorgifte de familie met de grootste overlap.
    /// Elke grens gaat door <see cref="Bewaak"/>. Een afgewezen fragment komt niet terug; een menselijk vak wordt nooit geraakt
    /// (botsing = reviewitem).
    /// </summary>
    private Doorgifte GeefDoor(SqliteConnection v, SegmentItem bron, Tijdvak referentie, DateTimeOffset nu, Func<SegmentItem, AudioAflevering?>? audio)
    {
        var modus = DoorgeefModus;
        if (modus == "off" || bron.Serie is null || !Menselijk(referentie))
        {
            return new(modus, 0, 0, 0);
        }

        var doelen = (referentie.Type is MediaSegmentType.Intro or MediaSegmentType.Outro && bron.Seizoen is not null ? audio?.Invoke(bron) : null) is { } bronAudio
            ? DoelenUitAudio(v, bron, bronAudio, referentie, audio!)
            : DoelenUitFamilie(v, bron, referentie);
        return Verwerk(v, bron, doelen, modus == "apply", nu, _schakelaars.OutroEofGuard);
    }

    private static IEnumerable<(SegmentItem Doel, Tijdvak Ruw)> DoelenUitAudio(
        SqliteConnection v, SegmentItem bron, AudioAflevering bronAudio, Tijdvak referentie, Func<SegmentItem, AudioAflevering?> audio)
    {
        const double T = TimeSpan.TicksPerSecond;
        foreach (var doel in Selectie(v, bron.Bibliotheek, bron.Serie).Where(i => i.ItemId != bron.ItemId && i.Seizoen == bron.Seizoen && i is { Wees: false, Heruitlijnen: false })
            .OrderBy(i => i.Aflevering).ThenBy(i => i.ItemId))
        {
            if (audio(doel) is { } doelAudio && ReferentieUitlijning.Zoek(bronAudio, referentie.Start / T, referentie.Einde / T, doelAudio) is { } plek)
            {
                yield return (doel, new Tijdvak(referentie.Type, (long)Math.Round(plek.Van * T), (long)Math.Round(plek.Tot * T), "propagated", plek.Zekerheid));
            }
        }
    }

    private static IEnumerable<(SegmentItem Doel, Tijdvak Ruw)> DoelenUitFamilie(SqliteConnection v, SegmentItem bron, Tijdvak referentie)
    {
        long Over(FamilieLid l) => Overlap(l.Start, l.Einde, referentie.Start, referentie.Einde);
        var keuze = Families(v, bron.Serie)
            .Select(f => (Familie: f, Lid: f.Leden.Where(l => l.ItemId == bron.ItemId).OrderByDescending(Over).FirstOrDefault()))
            .Where(x => x.Lid is not null && Over(x.Lid) > 0)
            .OrderByDescending(x => Over(x.Lid!)).ThenBy(x => x.Familie.FamilieId, StringComparer.Ordinal).FirstOrDefault();
        if (keuze.Lid is not { } eigen)
        {
            yield break;
        }

        var (verschuifStart, verschuifEinde) = (referentie.Start - eigen.Start, referentie.Einde - eigen.Einde);
        foreach (var lid in keuze.Familie.Leden.Where(l => l.ItemId != bron.ItemId).GroupBy(l => l.ItemId).Select(g => g.OrderBy(l => l.Start).First()))
        {
            if (Vind(v, lid.ItemId) is { Wees: false, Heruitlijnen: false } doel)
            {
                var zekerheid = Math.Round((double)Math.Min(eigen.Einde - eigen.Start, lid.Einde - lid.Start) / Math.Max(eigen.Einde - eigen.Start, lid.Einde - lid.Start), 3);
                yield return (doel, new Tijdvak(referentie.Type, lid.Start + verschuifStart, lid.Einde + verschuifEinde, "propagated", zekerheid));
            }
        }
    }

    /// <summary>Gezag en bewaking per doel: post-credit-marge, onderdrukking, botsing met mens = reviewitem, dan voorstel of toepassen.</summary>
    private static Doorgifte Verwerk(SqliteConnection v, SegmentItem bron, IEnumerable<(SegmentItem Doel, Tijdvak Ruw)> doelen, bool toepassen, DateTimeOffset nu, double eofGuard)
    {
        int voorgesteld = 0, toegepast = 0, conflicten = 0, bewaakt = 0;
        foreach (var (doel, ruw) in doelen.ToList())
        {
            var (vak, geknipt) = Bewaak(doel, ruw, eofGuard);
            bewaakt += geknipt ? 1 : 0;
            if (vak is null)
            {
                // Bij twijfel niet overslaan: de grens valt in de post-credit-marge of breekt een lengteregel.
                BewaarVoorstel(v, doel.ItemId, "conflict", ruw with { Start = Math.Clamp(ruw.Start, 0, doel.Duur), Einde = Math.Clamp(ruw.Einde, 0, doel.Duur) }, bron.ItemId, nu);
                conflicten++;
                continue;
            }

            if (doel.IsAfgewezen(vak) || doel.Kandidaten.Any(k => Menselijk(k) && k.Type == vak.Type && k.Start == vak.Start && k.Einde == vak.Einde))
            {
                continue; // onderdrukt, of de mens heeft precies deze grens al gezet
            }

            if (doel.Kandidaten.Any(k => Menselijk(k) && Raakt(k.Start, k.Einde, vak.Start, vak.Einde)))
            {
                BewaarVoorstel(v, doel.ItemId, "conflict", vak, bron.ItemId, nu);
                conflicten++;
                continue;
            }

            if (toepassen && ruw.Zekerheid >= ZekerheidToepassen && !doel.Bevestigd)
            {
                var nieuw = doel with { Kandidaten = [.. doel.Kandidaten.Where(k => !Raakt(k.Start, k.Einde, vak.Start, vak.Einde)).Append(vak).OrderBy(k => k.Start)] };
                nieuw.Controleer();
                SchrijfItem(v, nieuw);
                ZetDoel(v, nieuw);
                WisVoorstellen(v, doel.ItemId, vak);
                toegepast++;
                continue;
            }

            BewaarVoorstel(v, doel.ItemId, "propagation", vak, bron.ItemId, nu);
            voorgesteld++;
        }

        if (bewaakt > 0)
        {
            JlDatabase.Voer(v, "INSERT INTO leertellers VALUES('postcredit_guards_applied',$n) ON CONFLICT(naam) DO UPDATE SET aantal=aantal+$n", ("$n", bewaakt));
        }

        if (voorgesteld + toegepast + conflicten > 0)
        {
            Verschuif(v);
        }

        return new(toepassen ? "apply" : "propose", voorgesteld, toegepast, conflicten);
    }

    private static void WisVoorstellen(SqliteConnection v, Guid item, Tijdvak vak)
    {
        foreach (var (soort, oud, _) in Voorstellen(v, item).Where(p => p.Vak.Type == vak.Type && Raakt(p.Vak.Start, p.Vak.Einde, vak.Start, vak.Einde)))
        {
            JlDatabase.Voer(v, "DELETE FROM voorstellen WHERE item=$i AND soort=$s AND vak=$v", ("$i", Id(item)), ("$s", soort), ("$v", Schrijf(oud)));
        }
    }

    /// <summary>Een nieuw voorstel vervangt een overlappend ouder voorstel van hetzelfde type op dit item.</summary>
    private static void BewaarVoorstel(SqliteConnection v, Guid item, string soort, Tijdvak vak, Guid bron, DateTimeOffset nu)
    {
        WisVoorstellen(v, item, vak);
        JlDatabase.Voer(v, "INSERT OR REPLACE INTO voorstellen(item,soort,vak,bron,gemaakt) VALUES($i,$s,$v,$b,$t)",
            ("$i", Id(item)), ("$s", soort), ("$v", Schrijf(vak)), ("$b", Id(bron)), ("$t", nu.ToUnixTimeSeconds()));
    }

    private static List<(string Soort, Tijdvak Vak, DateTimeOffset Gemaakt)> Voorstellen(SqliteConnection v, Guid item) =>
        JlDatabase.Rijen(v, "SELECT soort, vak, gemaakt FROM voorstellen WHERE item=$i ORDER BY soort, vak", ("$i", Id(item)))
            .Select(r => ((string)r[0]!, Lees<Tijdvak>(r[1]), DateTimeOffset.FromUnixTimeSeconds((long)r[2]!))).ToList();

    /// <summary>De open voorstellen (bron <c>propagated</c>) van één item: zichtbaar in de kandidaatweergave, nooit gepubliceerd.</summary>
    internal Tijdvak[] Voorstellen(Guid item) => Db.Met(v => Voorstellen(v, item).Where(p => p.Soort == "propagation").Select(p => p.Vak).ToArray());

    // ---------- Voorkennis per serie en kalibratie per bibliotheek ----------

    /// <summary>Voorkennis per serie en type: gemiddelde en spreiding van begin en duur (s) van de menselijke vakken (minstens 2).</summary>
    internal static Dictionary<MediaSegmentType, (double Begin, double BeginSd, double Duur, double DuurSd)> Voorkennis(IEnumerable<SegmentItem> serie)
    {
        static (double, double) Verdeling(double[] w)
        {
            var gem = w.Average();
            return (gem, Math.Sqrt(w.Sum(x => (x - gem) * (x - gem)) / w.Length));
        }

        return serie.SelectMany(i => i.Kandidaten.Where(Menselijk)).GroupBy(k => k.Type).Where(g => g.Count() >= 2).ToDictionary(g => g.Key, g =>
        {
            var (begin, beginSd) = Verdeling([.. g.Select(k => k.Start / (double)TimeSpan.TicksPerSecond)]);
            var (duur, duurSd) = Verdeling([.. g.Select(k => (k.Einde - k.Start) / (double)TimeSpan.TicksPerSecond)]);
            return (begin, beginSd, duur, duurSd);
        });
    }

    /// <summary>Kenmerken van een kandidaat: constante, ruwe zekerheid, relatieve positie, duur (per 10 min) en voorkennisscore (zwak bewijs; 0,5 zonder voorkennis).</summary>
    internal static double[] Kenmerken(Tijdvak t, long duur, Dictionary<MediaSegmentType, (double Begin, double BeginSd, double Duur, double DuurSd)> voorkennis)
    {
        var score = .5;
        if (voorkennis.TryGetValue(t.Type, out var p))
        {
            var begin = (t.Start / (double)TimeSpan.TicksPerSecond - p.Begin) / Math.Max(p.BeginSd, 5);
            var lengte = ((t.Einde - t.Start) / (double)TimeSpan.TicksPerSecond - p.Duur) / Math.Max(p.DuurSd, 2);
            score = Math.Exp(-.5 * ((begin * begin) + (lengte * lengte)));
        }

        return [1, t.Zekerheid, t.Start / (double)duur, (t.Einde - t.Start) / (600.0 * TimeSpan.TicksPerSecond), score];
    }

    private static double Kans(double[] w, double[] x) => 1 / (1 + Math.Exp(-w.Zip(x, (a, b) => a * b).Sum()));

    /// <summary>Kleine logistische regressie (gradiëntafdaling, vaste stappen, L2 behalve de constante): deterministisch.</summary>
    internal static double[] Train(IReadOnlyList<(double[] X, int Y)> data)
    {
        var w = new double[data[0].X.Length];
        for (var stap = 0; stap < 500; stap++)
        {
            var gradient = new double[w.Length];
            foreach (var (x, y) in data)
            {
                var fout = Kans(w, x) - y;
                for (var j = 0; j < w.Length; j++)
                {
                    gradient[j] += fout * x[j] / data.Count;
                }
            }

            for (var j = 0; j < w.Length; j++)
            {
                w[j] -= .5 * (gradient[j] + (j == 0 ? 0 : .01 * w[j]));
            }
        }

        return w;
    }

    /// <summary>Holdout: een vast vijfde deel van de items, op hun ID (niet op tijd of volgorde).</summary>
    internal static bool InHoldout(Guid item) => SegmentGegevens.Hash(Id(item))[0] is '0' or '1' or '2';

    /// <summary>
    /// Voorbeelden uit het correctielog van een bibliotheek: een bevestigd afgeleid vak = 1, een afgewezen = 0, met de ruwe zekerheid van vóór
    /// de correctie. Ongedaan gemaakte correcties tellen niet.
    /// </summary>
    private static List<(Guid Item, SegmentItem Stand, Tijdvak Vak, int Y)> Voorbeelden(SqliteConnection v, IEnumerable<SegmentItem> items)
    {
        var uit = new List<(Guid, SegmentItem, Tijdvak, int)>();
        foreach (var item in items)
        {
            var log = Log(v, item.ItemId);
            foreach (var r in log.Where(r => r.Op is "confirm" or "reject" && r.OngedaanDoor is null))
            {
                foreach (var vak in r.Voor.Kandidaten.Except(r.Na.Kandidaten).Where(k => !Menselijk(k)))
                {
                    uit.Add((item.ItemId, r.Voor, vak, r.Op == "confirm" ? 1 : 0));
                }
            }
        }

        return uit;
    }

    private static double Drempel(MediaSegmentType type) => type == MediaSegmentType.Intro ? .80 : .85;

    /// <summary>
    /// Traint een nieuwe kalibratieversie voor één bibliotheek en zet haar alleen actief als de holdout niet verslechtert (Brier-score
    /// niet hoger dan de actieve versie of, zonder versie, de ruwe zekerheid) én er 0 post-credit-schendingen op de holdout zijn.
    /// Een lege holdout of trainingsset faalt: er komt dan geen score en zeker geen "100 %" (V-005).
    /// </summary>
    internal Kalibratie Kalibreer(Guid bibliotheek, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        if (!_schakelaars.SegmentLeren.Leren)
        {
            return new Kalibratie(null, false, "learning_disabled", 0, null, null, 0);
        }

        var items = Selectie(v, bibliotheek, null);
        var voorkennis = items.GroupBy(i => i.Serie).ToDictionary(g => g.Key ?? Guid.Empty, g => Voorkennis(g));
        var voorbeelden = Voorbeelden(v, items).Select(x => (x.Item, x.Stand, x.Vak, X: Kenmerken(x.Vak, x.Stand.Duur, voorkennis[x.Stand.Serie ?? Guid.Empty]), x.Y)).ToList();
        var holdout = voorbeelden.Where(x => InHoldout(x.Item)).ToList();
        var training = voorbeelden.Where(x => !InHoldout(x.Item)).Select(x => (x.X, x.Y)).ToList();
        string? reden = holdout.Count == 0 ? "empty_holdout" : training.Select(x => x.Y).Distinct().Count() < 2 ? "insufficient_training" : null;
        var versie = JlDatabase.Getal(v, "SELECT coalesce(max(versie),0)+1 FROM kalibratie WHERE library=$l", ("$l", Id(bibliotheek)));
        if (reden is not null)
        {
            return new Kalibratie(null, false, reden, holdout.Count, null, null, 0);
        }

        var w = Train(training);
        var actief = ActieveGewichten(v, bibliotheek);
        double Brier(Func<double[], Tijdvak, double> p) => holdout.Average(x => Math.Pow(p(x.X, x.Vak) - x.Y, 2));
        var basis = Math.Round(Brier((x, t) => actief is null ? t.Zekerheid : Kans(actief, x)), 6);
        var nieuw = Math.Round(Brier((x, _) => Kans(w, x)), 6);
        var schendingen = holdout.Count(x => x.Vak.Type != MediaSegmentType.Preview && Kans(w, x.X) >= Drempel(x.Vak.Type) &&
            (x.Stand.Beschermd ?? []).Any(b => Raakt(b[0], b[1], x.Vak.Start, x.Vak.Einde)));
        var aan = nieuw <= basis && schendingen == 0;
        reden = schendingen > 0 ? "postcredit_violation" : aan ? "activated" : "holdout_worse";
        if (aan)
        {
            JlDatabase.Voer(v, "UPDATE kalibratie SET actief=0 WHERE library=$l", ("$l", Id(bibliotheek)));
        }

        var meting = new JsonObject { ["n"] = holdout.Count, ["brier_basis"] = basis, ["brier_nieuw"] = nieuw, ["schendingen"] = schendingen, ["reden"] = reden };
        JlDatabase.Voer(v, "INSERT INTO kalibratie VALUES($l,$v,$w,$h,$a,$t)", ("$l", Id(bibliotheek)), ("$v", versie),
            ("$w", Schrijf(w)), ("$h", meting.ToJsonString()), ("$a", aan ? 1 : 0), ("$t", nu.ToUnixTimeSeconds()));
        return new Kalibratie(versie, aan, reden, holdout.Count, basis, nieuw, schendingen);
    });

    /// <summary>Terugrol: de actieve versie gaat uit en de vorige versie die ooit door de holdout kwam wordt weer actief (of geen: ruwe zekerheid).</summary>
    internal long? RolKalibratieTerug(Guid bibliotheek) => Db.Transactioneel(v =>
    {
        var nu = JlDatabase.Scalar(v, "SELECT versie FROM kalibratie WHERE library=$l AND actief=1", ("$l", Id(bibliotheek))) as long?;
        if (nu is null)
        {
            return (long?)null;
        }

        JlDatabase.Voer(v, "UPDATE kalibratie SET actief=0 WHERE library=$l", ("$l", Id(bibliotheek)));
        var vorige = JlDatabase.Scalar(v, "SELECT max(versie) FROM kalibratie WHERE library=$l AND versie<$v AND json_extract(holdout,'$.reden')='activated'",
            ("$l", Id(bibliotheek)), ("$v", nu)) as long?;
        if (vorige is long p)
        {
            JlDatabase.Voer(v, "UPDATE kalibratie SET actief=1 WHERE library=$l AND versie=$v", ("$l", Id(bibliotheek)), ("$v", p));
        }

        Verschuif(v);
        return vorige;
    });

    internal long? ActieveKalibratie(Guid bibliotheek) => Db.Met(v =>
        JlDatabase.Scalar(v, "SELECT versie FROM kalibratie WHERE library=$l AND actief=1", ("$l", Id(bibliotheek))) as long?);

    private static double[]? ActieveGewichten(SqliteConnection v, Guid bibliotheek) =>
        JlDatabase.Scalar(v, "SELECT gewichten FROM kalibratie WHERE library=$l AND actief=1", ("$l", Id(bibliotheek))) is string s ? Lees<double[]>(s) : null;

    /// <summary>Past de actieve kalibratie toe op gedetecteerde vakken (alleen met LearningEnabled); andere bronnen blijven ongemoeid.</summary>
    private Tijdvak[] Kalibreerd(SqliteConnection v, SegmentItem item, IEnumerable<Tijdvak> vakken)
    {
        if (!_schakelaars.SegmentLeren.Leren || ActieveGewichten(v, item.Bibliotheek) is not { } w)
        {
            return [.. vakken];
        }

        var voorkennis = Voorkennis(Selectie(v, item.Bibliotheek, item.Serie).Where(i => item.Serie.HasValue || i.ItemId == item.ItemId));
        return [.. vakken.Select(t => t.Bron == "detected" ? t with { Zekerheid = Math.Round(Kans(w, Kenmerken(t, item.Duur, voorkennis)), 3) } : t)];
    }

    // ---------- Heranalyse (routes 10 en 11) ----------

    private static IEnumerable<SegmentItem> InBereik(IEnumerable<SegmentItem> items, Analysebereik b) => items.Where(i => !i.Wees &&
        i.Bibliotheek == b.Bibliotheek && (b.Serie is null || i.Serie == b.Serie) && (b.Seizoen is null || i.Seizoen == b.Seizoen) &&
        (b.Item is null || i.ItemId == b.Item));

    internal IReadOnlyList<SegmentItem> InBereik(Analysebereik bereik) => InBereik(Selectie(bereik.Bibliotheek, null), bereik).ToList();

    /// <summary>
    /// Route 10: legt een taak vast (de planner bepaalt wanneer ze draait). Een open taak voor hetzelfde bereik met dezelfde modus, of een
    /// open <c>rederive</c>, geeft 409 <c>already_queued</c> met haar <c>job_id</c>. Afgeronde taken blijven 30 dagen leesbaar.
    /// </summary>
    internal (Guid Id, int Aantal) VraagAnalyse(Analysebereik bereik, string modus, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        JlDatabase.Voer(v, "DELETE FROM analysejobs WHERE stand IN ('done','failed') AND gemaakt<$t", ("$t", nu.AddDays(-30).ToUnixTimeSeconds()));
        var sleutel = Schrijf(bereik);
        if (JlDatabase.Scalar(v, "SELECT id FROM analysejobs WHERE bereik=$b AND stand IN ('queued','running','paused') AND (modus=$m OR modus='rederive') LIMIT 1",
            ("$b", sleutel), ("$m", modus)) is string bestaand)
        {
            throw Fouten.Conflict("already_queued", new JsonObject { ["job_id"] = Guid.ParseExact(bestaand, "N") });
        }

        var id = Guid.NewGuid();
        var aantal = InBereik(Selectie(v, bereik.Bibliotheek, null), bereik).Count();
        JlDatabase.Voer(v, "INSERT INTO analysejobs VALUES($id,$b,$l,$m,'queued',NULL,0,$n,'[]',$t)", ("$id", Id(id)), ("$b", sleutel),
            ("$l", Id(bereik.Bibliotheek)), ("$m", modus), ("$n", aantal), ("$t", nu.ToUnixTimeSeconds()));
        return (id, aantal);
    });

    private static Analysetaak LeesTaak(object?[] r) => new(Guid.ParseExact((string)r[0]!, "N"), Lees<Analysebereik>(r[1]), (string)r[2]!, (string)r[3]!,
        (string?)r[4], (int)(long)r[5]!, (int)(long)r[6]!, Lees<string[]>(r[7]));

    private const string TaakKolommen = "SELECT id,bereik,modus,stand,reden,klaar,totaal,fouten FROM analysejobs";

    internal Analysetaak? Taak(Guid id) => Db.Met(v => JlDatabase.Rijen(v, TaakKolommen + " WHERE id=$id", ("$id", Id(id))).Select(LeesTaak).SingleOrDefault());

    /// <summary>Neemt de wachtende en gepauzeerde taken in behandeling (stand <c>running</c>).</summary>
    internal IReadOnlyList<Analysetaak> StartTaken() => Db.Transactioneel(v =>
    {
        var taken = JlDatabase.Rijen(v, TaakKolommen + " WHERE stand IN ('queued','paused','running') ORDER BY gemaakt, id").Select(LeesTaak).ToList();
        // Er draait hooguit één controle: een taak die nog op running staat, bleef hangen na een fout of herstart.
        JlDatabase.Voer(v, "UPDATE analysejobs SET stand='running', reden=NULL WHERE stand IN ('queued','paused')");
        return (IReadOnlyList<Analysetaak>)taken.Select(t => t with { Stand = "running", Reden = null }).ToList();
    });

    /// <summary>Zet een lopende taak op <c>paused</c> (met reden), <c>done</c> of <c>failed</c> (met foutcodes).</summary>
    internal void RondTaakAf(Guid id, string stand, string? reden, IReadOnlyList<string>? fouten = null) => Db.Met(v => JlDatabase.Voer(v,
        "UPDATE analysejobs SET stand=$s, reden=$r, klaar=CASE WHEN $s='done' THEN totaal ELSE klaar END, fouten=$f WHERE id=$id AND stand='running'",
        ("$s", stand), ("$r", reden), ("$f", Schrijf(fouten ?? [])), ("$id", Id(id))));

    // ---------- Kwaliteitscijfers (route 13) ----------

    /// <summary>
    /// Route 13: doorlopende cijfers per type. <c>published</c>, <c>confirmed</c>, <c>corrected</c> en <c>rejected</c> zijn de huidige stand
    /// (gepubliceerd, bevestigd, handmatig gezet, afgewezen); <c>reports</c> en <c>median_abs_correction_s</c> tellen sinds <paramref name="sinds"/>.
    /// </summary>
    internal JsonObject Kwaliteit(Guid? bibliotheek, DateTimeOffset? sinds) => Db.Met(v =>
    {
        var items = Selectie(v, bibliotheek, null);
        var vanaf = sinds?.ToUnixTimeSeconds() ?? 0;
        var perType = new JsonObject();
        var segmentType = items.SelectMany(i => i.Kandidaten.Select(k => (Id: SegmentId(i.ItemId, k), k.Type))).GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.First().Type);
        var meldingen = JlDatabase.Rijen(v, "SELECT item, segment FROM reports WHERE gemaakt>=$t", ("$t", vanaf))
            .Where(r => bibliotheek is null || items.Any(i => Id(i.ItemId) == (string)r[0]!))
            .Select(r => r[1] is string s && segmentType.TryGetValue(Guid.ParseExact(s, "N"), out var t) ? (MediaSegmentType?)t : null).ToList();
        var verschuivingen = items.SelectMany(i => Log(v, i.ItemId)).Where(r => r.Op == "adjust" && r.Gemaakt.ToUnixTimeSeconds() >= vanaf && r.OngedaanDoor is null)
            .SelectMany(r => r.Na.Kandidaten.Except(r.Voor.Kandidaten).Where(Menselijk).Select(n => (n.Type, Fout: r.Voor.Kandidaten.Except(r.Na.Kandidaten)
                .Where(o => o.Type == n.Type).Select(o => Math.Max(Math.Abs(o.Start - n.Start), Math.Abs(o.Einde - n.Einde)) / (double)TimeSpan.TicksPerSecond)
                .DefaultIfEmpty(double.NaN).Min()))).Where(x => !double.IsNaN(x.Fout)).ToList();
        foreach (var naam in Voorkeurtypen)
        {
            var type = TypeVan(naam)!.Value;
            var fouten = verschuivingen.Where(x => x.Type == type).Select(x => x.Fout).Order().ToArray();
            perType[naam] = new JsonObject
            {
                ["published"] = items.Sum(i => JlDatabase.Scalar(v, "SELECT gepubliceerd FROM items WHERE id=$id", ("$id", Id(i.ItemId))) is string s ? Lees<Tijdvak[]>(s).Count(t => t.Type == type) : 0),
                ["confirmed"] = items.Sum(i => i.Kandidaten.Count(k => k.Type == type && k.Bron == "confirmed")),
                ["corrected"] = items.Sum(i => i.Kandidaten.Count(k => k.Type == type && k.Bron == "manual")),
                ["rejected"] = items.Sum(i => (i.Afgewezen ?? []).Count(k => k.Type == type)),
                ["reports"] = meldingen.Count(t => t == type),
                ["median_abs_correction_s"] = fouten.Length == 0 ? null : Math.Round(fouten.Length % 2 == 1 ? fouten[fouten.Length / 2] : (fouten[(fouten.Length / 2) - 1] + fouten[fouten.Length / 2]) / 2, 2),
            };
        }

        return new JsonObject
        {
            ["by_type"] = perType,
            ["reports_unassigned"] = meldingen.Count(t => t is null),
            ["postcredit_guards_applied"] = JlDatabase.Getal(v, "SELECT coalesce((SELECT aantal FROM leertellers WHERE naam='postcredit_guards_applied'),0)"),
        };
    });

    /// <summary>Ruimt verlopen meldingen op: afgehandeld en ouder dan de bewaartermijn, of open en ouder dan 180 dagen (F6.4.5).</summary>
    private static void RuimMeldingen(SqliteConnection v, DateTimeOffset nu, int bewaarDagen)
    {
        var t = nu.ToUnixTimeSeconds();
        JlDatabase.Voer(v, "DELETE FROM reports WHERE (afgehandeld IS NOT NULL AND afgehandeld < $grens) OR gemaakt < $open",
            ("$grens", t - (bewaarDagen * 86400L)), ("$open", t - (180 * 86400L)));
    }

    /// <summary>De periodieke opruiming van meldingen (segmentcontrole).</summary>
    internal void RuimMeldingen(DateTimeOffset nu)
    {
        if (Db.Bestaat)
        {
            Db.Met(v => RuimMeldingen(v, nu, _schakelaars.Meldingen.BewaarDagen));
        }
    }

    internal static string Iso(long seconden) => DateTimeOffset.FromUnixTimeSeconds(seconden).ToString("O", CultureInfo.InvariantCulture);
}
