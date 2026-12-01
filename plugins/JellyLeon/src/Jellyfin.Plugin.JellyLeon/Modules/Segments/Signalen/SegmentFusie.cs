using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Modules.Segments.Audio;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments.Signalen;

/// <summary>De cuebron van één aflevering met haar bewijs.</summary>
internal sealed record CueAnalyse(CueSpoor Bron, IReadOnlyList<CueBewijs> Bewijs);

/// <summary>Een terugkerend fragment in één aflevering dat geen type heeft: intern, nooit gepubliceerd.</summary>
internal sealed record FragmentLid(Guid Id, double Van, double Tot, int Familie);

/// <summary>De uitkomst van de fusie: segmenten, alle families met hun rol, en de ongetypeerde fragmenten per aflevering.</summary>
internal sealed record FusieUitkomst(IReadOnlyList<AudioSegment> Segmenten, IReadOnlyList<AudioFamilie> Families, IReadOnlyList<FragmentLid> Fragmenten);

/// <summary>
/// Fusie van audio (de familiedetectie), hoofdstukken en ondertitelcues (B03-074, F6.3.3 stap 5). De grenzen komen
/// altijd van audio (en beeld, en hoofdstukken); ondertitels zijn zwak bewijs, want ze kunnen verschoven zijn: ze
/// verhogen of verlagen alleen de zekerheid of houden een introkandidaat tegen, en verschuiven nooit een grens.
/// Zonder cuebron blijft de audio-uitkomst ongewijzigd.
/// </summary>
internal static class SegmentFusie
{
    /// <summary>Ondertitels kunnen enkele seconden verschoven zijn; bewijs binnen deze marge telt als overlappend.</summary>
    public const double Tolerantie = 5;

    /// <summary>Een introkandidaat waarvan minstens dit deel dialoog is (zonder muziek of OP-stijl) is een terugkerend fragment.</summary>
    public const double DialoogGrens = .5;

    /// <summary>Het plafond van wat ondertitels kunnen opleveren: nooit het niveau van een menselijke bevestiging.</summary>
    public const double MaxZekerheid = .95;

    // Gewichten in log-odds. Afgesproken regels op de synthetische ontwikkelset, niet gekalibreerd op echte afleveringen (BG-34).
    internal const double GewichtRecapZin = 1.2;
    internal const double GewichtPreviewZin = 1.2;
    internal const double GewichtMuziek = 1.0;

    public static FusieUitkomst Fuseer(AudioUitkomst audio, IReadOnlyDictionary<Guid, CueAnalyse> cues)
    {
        ArgumentNullException.ThrowIfNull(audio);
        ArgumentNullException.ThrowIfNull(cues);
        var segmenten = new List<AudioSegment>();
        var fragmenten = new List<FragmentLid>();
        foreach (var s in audio.Segmenten)
        {
            if (!cues.TryGetValue(s.Id, out var cue))
            {
                segmenten.Add(s);
                continue;
            }

            bool Nabij(params BewijsSoort[] soorten) => cue.Bewijs.Any(b => soorten.Contains(b.Soort)
                && b.Tot >= s.Van - Tolerantie && b.Van <= s.Tot + Tolerantie);
            var gewicht = 0.0;
            switch (s.Type)
            {
                case MediaSegmentType.Intro when Nabij(BewijsSoort.Muziek, BewijsSoort.OpStijl):
                    gewicht = GewichtMuziek;
                    break;
                case MediaSegmentType.Intro when CueSignalen.Dialoogdekking(cue.Bron, s.Van, s.Tot) >= DialoogGrens:
                    // Een herhaald fragment vol dialoog en zonder muziek is geen intro; het wacht op een editor.
                    fragmenten.Add(new FragmentLid(s.Id, s.Van, s.Tot, s.Familie));
                    continue;
                case MediaSegmentType.Recap when Nabij(BewijsSoort.RecapZin):
                    gewicht = GewichtRecapZin;
                    break;
                case MediaSegmentType.Preview when Nabij(BewijsSoort.PreviewZin):
                    gewicht = GewichtPreviewZin;
                    break;
            }

            segmenten.Add(gewicht == 0 ? s : s with { Zekerheid = Versterk(s.Zekerheid, gewicht) });
        }

        // Een familie waarvan geen enkel lid nog een segment is, is terugkerend; de leden zijn fragmenten.
        var families = audio.Families.Select(f => f.Rol is "intro" or "recap" or "preview" && segmenten.All(s => s.Familie != f.Index)
            ? f with { Rol = "recurring" } : f).ToList();
        foreach (var familie in families.Where(f => f.Rol == "recurring"))
        {
            fragmenten.AddRange(familie.Leden.Where(l => fragmenten.All(x => !(x.Id == l.Id && x.Familie == familie.Index)))
                .Select(l => new FragmentLid(l.Id, l.Van, l.Tot, familie.Index)));
        }

        return new FusieUitkomst(segmenten, families, fragmenten);
    }

    private static double Versterk(double zekerheid, double gewicht)
    {
        var p = Math.Clamp(zekerheid, .01, .99);
        var logit = Math.Log(p / (1 - p)) + gewicht;
        return Math.Max(zekerheid, Math.Min(MaxZekerheid, Math.Round(1 / (1 + Math.Exp(-logit)), 4)));
    }
}
