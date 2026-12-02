using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>De bekende feiten over één ondertitelspoor voor niveau 3: de tag, de taal uit de tekst en de syncmeting (extern spoor), alles uit de F3-toolkit.</summary>
internal sealed record OndertitelFeit(KwaliteitOndertitel Spoor, TekstTaal? TaalUitTekst, SyncMeting? Sync);

/// <summary>
/// Niveau 3 (B03-054): teksttaal tegen tag en ondertitelsync. Zuivere functie op de metingen van de F3-toolkit (<c>subtitle.inventory</c> en
/// <c>subtitle.sync</c>); geen tweede meter. Alles wat niet te meten is, is <c>onbekend</c> met een reden, nooit stil in orde.
/// </summary>
internal static partial class Detectie
{
    /// <summary>Een taaluitspraak over de tekst pas vanaf dit aantal tekens (korte tekst is te weinig bewijs).</summary>
    public const int MinTekens = 100;

    /// <summary>Een taaluitspraak over de tekst pas vanaf deze zekerheid van de taaldetector.</summary>
    public const double MinZekerheid = 0.9;

    /// <summary>Verschuiving (s) vanaf waar de sync een bevinding van gewicht <c>middel</c> is.</summary>
    public const double OffsetMiddel = 0.5;

    /// <summary>Verschuiving (s) vanaf waar de sync een aanwijzing is.</summary>
    public const double OffsetAanwijzing = 0.25;

    /// <summary>Boven deze verschuiving (s) hoort de ondertitel waarschijnlijk bij een andere versie van de film.</summary>
    public const double OffsetAndereVersie = 30;

    /// <summary>De marge van de framerate-factor rond 1 waarbinnen geen drift wordt gemeld.</summary>
    public const double FactorMarge = 0.005;

    private static readonly Dictionary<string, string> _taalcodes = new(StringComparer.Ordinal)
    {
        ["nld"] = "nl", ["dut"] = "nl", ["dutch"] = "nl", ["nederlands"] = "nl", ["eng"] = "en", ["english"] = "en", ["deu"] = "de", ["ger"] = "de", ["german"] = "de",
        ["fra"] = "fr", ["fre"] = "fr", ["french"] = "fr", ["spa"] = "es", ["spanish"] = "es", ["ita"] = "it", ["italian"] = "it", ["por"] = "pt", ["portuguese"] = "pt",
        ["rus"] = "ru", ["jpn"] = "ja", ["zho"] = "zh", ["chi"] = "zh", ["kor"] = "ko", ["pol"] = "pl", ["tur"] = "tr", ["swe"] = "sv", ["nor"] = "no", ["nob"] = "no",
        ["nno"] = "no", ["dan"] = "da", ["fin"] = "fi", ["ces"] = "cs", ["cze"] = "cs", ["hun"] = "hu", ["ell"] = "el", ["gre"] = "el", ["heb"] = "he", ["ara"] = "ar",
        ["hin"] = "hi", ["ukr"] = "uk", ["ron"] = "ro", ["rum"] = "ro", ["bul"] = "bg", ["hrv"] = "hr", ["srp"] = "sr", ["slk"] = "sk", ["slo"] = "sk", ["cat"] = "ca",
    };

    /// <summary>
    /// Brengt een taalcode (ISO 639-1, 639-2/B of /T, een naam, met regio-suffix) terug tot de tweeletterige code, zoals MediaGuard audio/normalize.
    /// Een onbekende code blijft zoals ze is (kleine letters, zonder regio).
    /// </summary>
    public static string Taalcode(string? taal)
    {
        var code = (taal ?? string.Empty).Trim().ToLowerInvariant().Split('-', '_')[0];
        return _taalcodes.GetValueOrDefault(code, code);
    }

    /// <summary>Maakt de bevindingen van niveau 3 voor één video; <paramref name="toolkitWeg"/>: de toolkit meldde <c>dependency_unavailable</c> (of is uit).</summary>
    public static IReadOnlyList<Bevinding> Niveau3(IReadOnlyList<KwaliteitSpoor> sporen, IReadOnlyList<OndertitelFeit> ondertitels, bool toolkitWeg = false)
    {
        var groepen = new Dictionary<(string Type, string? Reden), (string Categorie, string Ernst, JsonArray Sporen)>();
        void Meld(string type, string categorie, string ernst, string? reden, int nr, JsonObject? meting = null)
        {
            if (!groepen.TryGetValue((type, reden), out var g))
            {
                groepen[(type, reden)] = g = (categorie, ernst, []);
            }

            g.Sporen.Add(new JsonObject(meting?.Select(p => KeyValuePair.Create(p.Key, p.Value?.DeepClone())) ?? []) { ["spoor"] = nr });
        }

        if (toolkitWeg)
        {
            Meld("not_checkable", "ondertitel", "onbekend", "toolkit_unavailable", 0);
        }

        if (sporen.Any(s => s.Soort == "audio"))
        {
            Meld("not_checkable", "taal", "onbekend", "stt_disabled", 0); // de taal van het geluid vraagt spraakherkenning; die staat in v1 uit
        }

        var nr = 0;
        foreach (var feit in ondertitels)
        {
            nr++;
            var o = feit.Spoor;
            if (o.Soort != "text")
            {
                Meld("not_checkable", "ondertitel", "onbekend", o.Soort == "image" ? "image_subtitle" : "webvtt_not_supported", nr);
                continue;
            }

            if (feit.TaalUitTekst is { } t && !o.Forced && !Onbepaald(o.Taal) && !Onbepaald(t.Taal) && t.Tekens >= MinTekens && t.Zekerheid >= MinZekerheid
                && Taalcode(t.Taal) != Taalcode(o.Taal))
            {
                Meld("subtitle_language_mismatch", "taal", "middel", null, nr, new JsonObject
                {
                    ["tag"] = Taalcode(o.Taal),
                    ["gemeten"] = Taalcode(t.Taal),
                    ["zekerheid"] = Math.Round(t.Zekerheid, 3),
                    ["tekens"] = t.Tekens,
                });
            }

            if (o.Pad is not null)
            {
                Sync(feit, nr, Meld);
            }
        }

        return groepen.Select(g => new Bevinding(g.Key.Type, g.Value.Categorie, g.Value.Ernst, "3", null, g.Key.Reden, [], new JsonObject { ["sporen"] = g.Value.Sporen })).ToList();
    }

    private static void Sync(OndertitelFeit feit, int nr, Action<string, string, string, string?, int, JsonObject?> meld)
    {
        if (feit.Sync is not { } s)
        {
            meld("not_checkable", "ondertitel", "onbekend", "sync_not_measured", nr, null);
            return;
        }

        var onzeker = s.Uitkomst == "te_beoordelen"; // een twijfelmeting (bijvoorbeeld een vermoedelijke knip) wordt nooit hoger dan een aanwijzing
        switch (s.Uitkomst)
        {
            case "andere_versie":
                meld("subtitle_wrong_version", "ondertitel", "aanwijzing", "andere_versie", nr, null);
                return;
            case "gesynchroniseerd" or "te_beoordelen":
                break;
            case "niet_te_synchroniseren" when s.Reden == "geen_dialoog_bij_cues" && feit.Spoor.Standaard:
                meld("dialogue_missing_in_default_track", "ondertitel", "aanwijzing", s.Reden, nr, Metingen(s));
                return;
            default:
                meld("not_checkable", "ondertitel", "onbekend", s.Reden ?? "sync_not_measured", nr, null);
                return;
        }

        var offset = Math.Abs(s.OffsetMs ?? 0) / 1000.0;
        if (offset > OffsetAndereVersie)
        {
            meld("subtitle_wrong_version", "ondertitel", "aanwijzing", "offset_boven_30s", nr, Metingen(s));
            return;
        }

        if (s.Factor is { } f && Math.Abs(f - 1) > FactorMarge)
        {
            meld("subtitle_framerate_drift", "ondertitel", onzeker ? "aanwijzing" : "middel", onzeker ? "meting_onzeker" : null, nr, Metingen(s));
        }

        if (offset >= OffsetAanwijzing)
        {
            var (ernst, reden) = onzeker ? ("aanwijzing", "meting_onzeker") : offset >= OffsetMiddel ? ("middel", null) : ("aanwijzing", "offset_klein");
            meld("subtitle_offset", "ondertitel", ernst, reden, nr, Metingen(s));
        }
    }

    private static JsonObject Metingen(SyncMeting s) => new()
    {
        ["uitkomst"] = s.Uitkomst,
        ["offset_s"] = s.OffsetMs is { } o ? Math.Round(o / 1000.0, 3) : null,
        ["factor"] = s.Factor is { } f ? Math.Round(f, 6) : null,
        ["contrast"] = s.Contrast is { } c ? Math.Round(c, 3) : null,
    };
}
