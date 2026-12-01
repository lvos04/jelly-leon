using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments;

/// <summary>Families van terugkerende fragmenten (B03-074, F6.5.4 routes 7 en 8) en het effect van het label van een editor.</summary>
internal sealed partial class SegmentsModule
{
    internal static readonly string[] Labels = ["intro", "credits", "recap", "preview", "commercial", "recurring", "ignore"];

    private const string FamilieSchema = """
        CREATE TABLE families(id TEXT PRIMARY KEY, library TEXT NOT NULL, series TEXT NOT NULL, inhoud TEXT NOT NULL);
        CREATE INDEX families_serie ON families(series);
        """;

    private static MediaSegmentType? TypeVan(string rol) => rol switch
    {
        "intro" => MediaSegmentType.Intro, "credits" => MediaSegmentType.Outro, "recap" => MediaSegmentType.Recap,
        "preview" => MediaSegmentType.Preview, "commercial" => MediaSegmentType.Commercial, _ => null,
    };

    internal IReadOnlyList<Familie> Families(Guid? serie = null) => Db.Met(v => Families(v, serie));

    private static List<Familie> Families(SqliteConnection v, Guid? serie) => JlDatabase.Rijen(v,
        "SELECT inhoud FROM families WHERE ($s IS NULL OR series=$s) ORDER BY id", ("$s", serie?.ToString("N"))).Select(r => Lees<Familie>(r[0])).ToList();

    private static string NieuwId(Guid serie, FamilieLid referentie, int teller) => SegmentGegevens.Hash(
        FormattableString.Invariant($"{serie:N}/{referentie.ItemId:N}/{referentie.Start / TimeSpan.TicksPerSecond}/{teller}"))[..32];

    private static bool Gelijk(FamilieLid a, FamilieLid b) => a.ItemId == b.ItemId &&
        2 * Math.Max(0, Math.Min(a.Einde, b.Einde) - Math.Max(a.Start, b.Start)) >= Math.Max(a.Einde, b.Einde) - Math.Min(a.Start, b.Start);

    /// <summary>
    /// Zet de gedetecteerde families van één serie in segments.db. Een bestaande familie blijft haar id en label houden zolang
    /// ze een lid deelt (IoU ≥ 0,5); een familie zonder label die niet meer bestaat vervalt, een gelabelde blijft staan. Een
    /// label van een editor wordt daarna weer op de leden toegepast, ook op nieuwe afleveringen.
    /// </summary>
    internal string?[] BewaarFamilies(Guid bibliotheek, Guid serie, IReadOnlyList<(string Rol, FamilieLid[] Leden)> gevonden) => Db.Transactioneel(v =>
    {
        var ids = new string?[gevonden.Count];
        var oud = Families(v, serie);
        var gebruikt = new HashSet<string>(StringComparer.Ordinal);
        var nieuw = new List<Familie>();
        var wijziging = false;
        for (var n = 0; n < gevonden.Count; n++)
        {
            var (rol, leden) = gevonden[n];
            if (leden.Length == 0)
            {
                continue;
            }

            var passend = oud.Where(o => !gebruikt.Contains(o.FamilieId))
                .Select(o => (Familie: o, Aantal: leden.Count(l => o.Leden.Any(x => Gelijk(x, l)))))
                .Where(x => x.Aantal > 0).OrderByDescending(x => x.Aantal).ThenBy(x => x.Familie.FamilieId, StringComparer.Ordinal).Select(x => x.Familie).FirstOrDefault();
            // Een gelabelde familie houdt haar oude leden: een lid waarvan nu de cache ontbreekt, blijft bij ignore of recurring bereikt.
            var gesorteerd = leden.Concat(passend?.Label is null ? [] : passend.Leden.Where(o => leden.All(l => l.ItemId != o.ItemId)))
                .OrderBy(l => l.ItemId).ThenBy(l => l.Start).ToArray();
            var teller = 0;
            var id = passend?.FamilieId;
            while (id is null || (passend is null && (gebruikt.Contains(id) || oud.Any(o => o.FamilieId == id))))
            {
                id = NieuwId(serie, gesorteerd[0], teller++);
            }

            gebruikt.Add(id);
            ids[n] = id;
            nieuw.Add(new Familie(id, bibliotheek, serie, rol, passend?.Label, gesorteerd));
        }

        foreach (var weg in oud.Where(o => !gebruikt.Contains(o.FamilieId) && o.Label is null))
        {
            JlDatabase.Voer(v, "DELETE FROM families WHERE id=$id", ("$id", weg.FamilieId));
            wijziging = true;
        }

        foreach (var familie in nieuw)
        {
            var huidig = oud.FirstOrDefault(o => o.FamilieId == familie.FamilieId);
            if (huidig is null || Schrijf(huidig) != Schrijf(familie))
            {
                JlDatabase.Voer(v, "INSERT INTO families(id,library,series,inhoud) VALUES($id,$l,$s,$j) ON CONFLICT(id) DO UPDATE SET inhoud=excluded.inhoud",
                    ("$id", familie.FamilieId), ("$l", Id(bibliotheek)), ("$s", Id(serie)), ("$j", Schrijf(familie)));
                wijziging = true;
            }

            if (familie.Label is not null && Toepassen(v, familie) > 0)
            {
                wijziging = true;
            }
        }

        if (wijziging)
        {
            Verschuif(v);
        }

        return ids;
    });

    /// <summary>
    /// Een editor kiest het type van een familie. Het type wordt op alle leden toegepast als afgeleid vak (<c>propagated</c>, zekerheid 1;
    /// mens gaat voor gedetecteerd, en een handmatig of bevestigd vak blijft staan). <c>recurring</c> en <c>ignore</c> trekken het
    /// effect van een eerder label terug; <c>ignore</c> onthoudt de afwijzing ook voor een volgende analyse.
    /// </summary>
    internal (Familie Familie, int Geraakt) ZetLabel(string familieId, string label, string ifMatch, string actor, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        if (!Labels.Contains(label, StringComparer.Ordinal))
        {
            throw Fouten.Validatie(("label", "invalid_label", "Kies intro, credits, recap, preview, commercial, recurring of ignore."));
        }

        var huidig = JlDatabase.Scalar(v, "SELECT inhoud FROM families WHERE id=$id", ("$id", familieId)) is string s ? Lees<Familie>(s) : throw Fouten.NietGevonden();
        if (!string.Equals(ifMatch, huidig.Etag, StringComparison.Ordinal))
        {
            throw Fouten.PreconditieMislukt(huidig.Etag);
        }

        var nieuw = huidig with { Label = label == huidig.Rol && label != "ignore" ? null : label };
        JlDatabase.Voer(v, "UPDATE families SET inhoud=$j WHERE id=$id", ("$j", Schrijf(nieuw)), ("$id", familieId));
        var geraakt = Toepassen(v, nieuw);
        Audit(v, "familielabel", actor, label + " " + familieId, nu);
        Verschuif(v);
        return (nieuw, geraakt);
    });

    /// <summary>Past het effect van een familie op haar leden toe (voor het label) of trekt het terug. Geeft het aantal gewijzigde items.</summary>
    private static int Toepassen(SqliteConnection v, Familie familie)
    {
        var type = TypeVan(familie.Effectief);
        var gewijzigd = 0;
        foreach (var lid in familie.Leden)
        {
            if (Vind(v, lid.ItemId) is not { Wees: false, Heruitlijnen: false, Bevestigd: false } item)
            {
                continue;
            }

            bool Raakt(Tijdvak t) => Math.Min(t.Einde, lid.Einde) > Math.Max(t.Start, lid.Start);
            // Het eerdere effect van deze familie op dit lid gaat eerst weg; een handmatig of bevestigd vak nooit.
            var kandidaten = item.Kandidaten.Where(k => !(k.Bron == "propagated" && k.Start == lid.Start && k.Einde == lid.Einde)).ToList();
            var afgewezen = item.Afgewezen;
            if (type is { } t && kandidaten.All(k => k.Bron is not ("manual" or "confirmed") || !Raakt(k)))
            {
                kandidaten.RemoveAll(k => Raakt(k) && k.Bron != "manual" && k.Bron != "confirmed");
                kandidaten.Add(new Tijdvak(t, lid.Start, lid.Einde, "propagated", 1));
            }
            else if (familie.Label == "ignore" && TypeVan(familie.Rol) is { } auto)
            {
                kandidaten.RemoveAll(k => Raakt(k) && k.Bron == "detected");
                var vak = new Tijdvak(auto, lid.Start, lid.Einde, "detected", 1);
                afgewezen = item.IsAfgewezen(vak) ? afgewezen : [.. afgewezen ?? [], vak];
            }

            var bijgewerkt = item with
            {
                Kandidaten = kandidaten.OrderBy(k => k.Start).ToArray(), Afgewezen = afgewezen,
            };
            if (Schrijf(bijgewerkt) == Schrijf(item))
            {
                continue;
            }

            bijgewerkt.Controleer();
            SchrijfItem(v, bijgewerkt);
            ZetDoel(v, bijgewerkt);
            gewijzigd++;
        }

        return gewijzigd;
    }
}
