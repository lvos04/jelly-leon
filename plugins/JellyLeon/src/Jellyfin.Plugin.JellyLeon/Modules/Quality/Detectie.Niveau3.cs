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

    // De ISO 639-2 B- en T-codes naar ISO 639-1, uit de iso6392.txt van Jellyfin (Emby.Server.Implementations/Localization), alleen de talen met een tweeletterige code.
    private static readonly Dictionary<string, string> _taalcodes = new(StringComparer.Ordinal)
    {
        ["aar"] = "aa", ["abk"] = "ab", ["afr"] = "af", ["aka"] = "ak", ["amh"] = "am", ["ara"] = "ar", ["arg"] = "an", ["asm"] = "as",
        ["ava"] = "av", ["ave"] = "ae", ["aym"] = "ay", ["aze"] = "az", ["bak"] = "ba", ["bam"] = "bm", ["bel"] = "be", ["ben"] = "bn",
        ["bih"] = "bh", ["bis"] = "bi", ["bod"] = "bo", ["tib"] = "bo", ["bos"] = "bs", ["bre"] = "br", ["bul"] = "bg", ["cat"] = "ca",
        ["ces"] = "cs", ["cze"] = "cs", ["cha"] = "ch", ["che"] = "ce", ["chu"] = "cu", ["chv"] = "cv", ["cor"] = "kw", ["cos"] = "co",
        ["cre"] = "cr", ["cym"] = "cy", ["wel"] = "cy", ["dan"] = "da", ["deu"] = "de", ["ger"] = "de", ["div"] = "dv", ["dzo"] = "dz",
        ["ell"] = "el", ["gre"] = "el", ["eng"] = "en", ["epo"] = "eo", ["est"] = "et", ["eus"] = "eu", ["baq"] = "eu", ["ewe"] = "ee",
        ["fao"] = "fo", ["fas"] = "fa", ["per"] = "fa", ["fij"] = "fj", ["fin"] = "fi", ["fra"] = "fr", ["fre"] = "fr", ["fry"] = "fy",
        ["ful"] = "ff", ["gla"] = "gd", ["gle"] = "ga", ["glg"] = "gl", ["glv"] = "gv", ["grn"] = "gn", ["guj"] = "gu", ["hat"] = "ht",
        ["hau"] = "ha", ["heb"] = "he", ["her"] = "hz", ["hin"] = "hi", ["hmo"] = "ho", ["hrv"] = "hr", ["hun"] = "hu", ["hye"] = "hy",
        ["arm"] = "hy", ["ibo"] = "ig", ["isl"] = "is", ["ice"] = "is", ["ido"] = "io", ["iii"] = "ii", ["iku"] = "iu", ["ile"] = "ie",
        ["ina"] = "ia", ["ind"] = "id", ["ipk"] = "ik", ["ita"] = "it", ["jav"] = "jv", ["jpn"] = "ja", ["kal"] = "kl", ["kan"] = "kn",
        ["kas"] = "ks", ["kat"] = "ka", ["geo"] = "ka", ["kau"] = "kr", ["kaz"] = "kk", ["khm"] = "km", ["kik"] = "ki", ["kin"] = "rw",
        ["kir"] = "ky", ["kom"] = "kv", ["kon"] = "kg", ["kor"] = "ko", ["kua"] = "kj", ["kur"] = "ku", ["lao"] = "lo", ["lat"] = "la",
        ["lav"] = "lv", ["lim"] = "li", ["lin"] = "ln", ["lit"] = "lt", ["ltz"] = "lb", ["lub"] = "lu", ["lug"] = "lg", ["mah"] = "mh",
        ["mal"] = "ml", ["mar"] = "mr", ["mkd"] = "mk", ["mac"] = "mk", ["mlg"] = "mg", ["mlt"] = "mt", ["mon"] = "mn", ["mri"] = "mi",
        ["mao"] = "mi", ["msa"] = "ms", ["may"] = "ms", ["mya"] = "my", ["bur"] = "my", ["nau"] = "na", ["nav"] = "nv", ["nbl"] = "nr",
        ["nde"] = "nd", ["ndo"] = "ng", ["nep"] = "ne", ["nld"] = "nl", ["dut"] = "nl", ["nno"] = "nn", ["nob"] = "nb", ["nor"] = "no",
        ["nya"] = "ny", ["oci"] = "oc", ["oji"] = "oj", ["ori"] = "or", ["orm"] = "om", ["oss"] = "os", ["pan"] = "pa", ["pli"] = "pi",
        ["pol"] = "pl", ["por"] = "pt", ["pus"] = "ps", ["que"] = "qu", ["roh"] = "rm", ["ron"] = "ro", ["rum"] = "ro", ["run"] = "rn",
        ["rus"] = "ru", ["sag"] = "sg", ["san"] = "sa", ["srp"] = "sr", ["sin"] = "si", ["slk"] = "sk", ["slo"] = "sk", ["slv"] = "sl",
        ["sme"] = "se", ["smo"] = "sm", ["sna"] = "sn", ["snd"] = "sd", ["som"] = "so", ["sot"] = "st", ["spa"] = "es", ["sqi"] = "sq",
        ["alb"] = "sq", ["srd"] = "sc", ["ssw"] = "ss", ["sun"] = "su", ["swa"] = "sw", ["swe"] = "sv", ["tah"] = "ty", ["tam"] = "ta",
        ["tat"] = "tt", ["tel"] = "te", ["tgk"] = "tg", ["tgl"] = "tl", ["tha"] = "th", ["tir"] = "ti", ["ton"] = "to", ["tsn"] = "tn",
        ["tso"] = "ts", ["tuk"] = "tk", ["tur"] = "tr", ["twi"] = "tw", ["uig"] = "ug", ["ukr"] = "uk", ["urd"] = "ur", ["uzb"] = "uz",
        ["ven"] = "ve", ["vie"] = "vi", ["vol"] = "vo", ["wln"] = "wa", ["wol"] = "wo", ["xho"] = "xh", ["yid"] = "yi", ["yor"] = "yo",
        ["zha"] = "za", ["zho"] = "zh", ["chi"] = "zh", ["zul"] = "zu",
    };

    private static readonly HashSet<string> _bekend = new(_taalcodes.Values.Append("no"), StringComparer.Ordinal);

    /// <summary>
    /// Brengt een taalcode (ISO 639-1, 639-2/B of /T, met regio-suffix) terug tot de tweeletterige code, zoals de taaldetector ze geeft.
    /// <c>null</c> als de code niet te herleiden is (bijvoorbeeld <c>und</c>, <c>zxx</c>): dan volgt geen taaluitspraak.
    /// </summary>
    public static string? Taalcode(string? taal)
    {
        var code = (taal ?? string.Empty).Trim().ToLowerInvariant().Split('-', '_')[0];
        code = code.Length == 2 ? code : _taalcodes.GetValueOrDefault(code) ?? string.Empty;
        code = code switch { "nb" or "nn" => "no", "iw" => "he", "in" => "id", "ji" => "yi", _ => code }; // py3langid geeft Bokmål en Nynorsk als no; oude codes naar de nieuwe
        return _bekend.Contains(code) ? code : null;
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

            if (feit.TaalUitTekst is not { } t || (t.Cues == 0 && t.Tekens == 0))
            {
                Meld("not_checkable", "ondertitel", "onbekend", "subtitle_not_measured", nr); // een tekstspoor zonder taalmeting is nooit stil in orde
            }
            else if (!o.Forced && !Onbepaald(o.Taal) && !Onbepaald(t.Taal) && t.Tekens >= MinTekens && t.Zekerheid >= MinZekerheid
                && Taalcode(o.Taal) is { } tag && Taalcode(t.Taal) is { } gemeten && tag != gemeten)
            {
                Meld("subtitle_language_mismatch", "taal", "middel", null, nr, new JsonObject
                {
                    ["tag"] = tag,
                    ["gemeten"] = gemeten,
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
