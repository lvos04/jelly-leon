using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations.Engine;

/// <summary>Een vector als oplopende term-ID's (ordinale termvolgorde) met gewichten; voor snelle cosinus (B03-039).</summary>
internal sealed record Compact(int[] Termen, double[] Gewichten);

internal sealed class Kenmerken
{
    private readonly HashSet<string> _zeldzaam;
    private readonly Dictionary<string, Compact> _compact;
    private readonly Dictionary<string, string> _type;
    private readonly string?[] _codes;
    private readonly Dictionary<string, int> _index;

    public Kenmerken(IEnumerable<Titel> titels)
    {
        var lijst = titels.ToArray();
        var termen = lijst.ToDictionary(t => t.Id, Termen, StringComparer.Ordinal);
        _type = lijst.ToDictionary(t => t.Id, t => t.QuotumType, StringComparer.Ordinal);
        var frequenties = termen.Values.SelectMany(t => t).CountBy(t => t).ToArray();
        _zeldzaam = frequenties.Where(p => p.Value <= 0.2 * termen.Count).Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var gewichten = frequenties.ToDictionary(p => p.Key, p => 1 + Math.Log((1.0 + termen.Count) / (1 + p.Value)), StringComparer.Ordinal);
        Vectoren = termen.ToDictionary(p => p.Key, p => Normaliseer(p.Value.ToDictionary(k => k, k => gewichten[k])), StringComparer.Ordinal);
        // De termen van een vector staan ordinaal gesorteerd (Termen), dus de ID's in dezelfde volgorde lopen op.
        var gesorteerd = frequenties.Select(p => p.Key).Order(StringComparer.Ordinal).ToArray();
        var index = _index = gesorteerd.Select((t, i) => (t, i)).ToDictionary(p => p.t, p => p.i, StringComparer.Ordinal);
        _codes = [.. gesorteerd.Select(t => (t.IndexOf('/', StringComparison.Ordinal) is var streep && streep < 0 ? t : t[..streep]) switch
        {
            "regisseur" => "same_director", "acteur" => "same_actor", "collectie" => "same_collection",
            "studio" => "same_studio", "genre" => "genre_match", _ => null,
        })];
        _compact = Vectoren.ToDictionary(p => p.Key, p => new Compact([.. p.Value.Keys.Select(k => index[k])], [.. p.Value.Values]), StringComparer.Ordinal);
    }

    public Dictionary<string, Dictionary<string, double>> Vectoren { get; }

    public bool HeeftZeldzaam(string id, HashSet<string> voorkeur) =>
        Vectoren[id].Keys.Any(k => _zeldzaam.Contains(k) && voorkeur.Contains(k));

    internal static string Genre(string naam) => naam.Trim().ToLowerInvariant() switch
    {
        "animatie" => "animation",
        "sci-fi" or "sciencefiction" or "science fiction" or "sci-fi & fantasy" => "sciencefiction",
        "avontuur" => "adventure",
        "actie" => "action",
        "komedie" => "comedy",
        "misdaad" => "crime",
        "familie" => "family",
        "geschiedenis" => "history",
        "muziek" => "music",
        "oorlog" => "war",
        "romantiek" => "romance",
        "documentaire" => "documentary",
        var ander => ander,
    };

    private static string[] Termen(Titel t)
    {
        var termen = new SortedSet<string>(StringComparer.Ordinal);
        void VoegToe(string prefix, IEnumerable<string> waarden)
        {
            foreach (var waarde in waarden.Where(s => !string.IsNullOrWhiteSpace(s)))
            {
                termen.Add(prefix + waarde.Trim().ToLowerInvariant());
            }
        }

        VoegToe("genre/", t.Genres.Select(Genre));
        VoegToe("tag/", t.Tags);
        VoegToe("studio/", t.Studios);
        VoegToe("regisseur/", t.Regisseurs);
        VoegToe("schrijver/", t.Schrijvers);
        VoegToe("acteur/", t.Acteurs.Take(5));
        VoegToe("collectie/", t.Collecties);
        VoegToe("type/", [t.Soort]);
        if (t.Keur is not null) { VoegToe("keur/", [t.Keur]); }
        if (t.Jaar is > 0) { termen.Add("decennium/" + (t.Jaar.Value / 10).ToString(CultureInfo.InvariantCulture)); }
        if (t.Waardering.HasValue) { termen.Add("rating/" + Math.Floor(t.Waardering.Value / 2).ToString(CultureInfo.InvariantCulture)); }
        if (t.Anime) { termen.Add("anime"); }
        return [.. termen];
    }

    public static Dictionary<string, double> Normaliseer(Dictionary<string, double> waarden)
    {
        var lengte = Math.Sqrt(waarden.Values.Sum(x => x * x));
        if (lengte > 0)
        {
            foreach (var sleutel in waarden.Keys) { waarden[sleutel] /= lengte; }
        }

        return waarden;
    }

    public Compact CompactVoor(string id) => _compact[id];

    /// <summary>Een gewogen termlijst als vaste rij per term-ID; termen buiten deze kenmerken vallen weg (geen vector heeft ze).</summary>
    public double[] Dicht(Dictionary<string, double> waarden)
    {
        var dicht = new double[_index.Count];
        foreach (var (term, gewicht) in waarden)
        {
            if (_index.TryGetValue(term, out var id)) { dicht[id] = gewicht; }
        }

        return dicht;
    }

    /// <summary>Gelijk aan Cosinus(vector, waarden) als de vector de kleinste is: per term van de vector, in termvolgorde.</summary>
    public static double Cosinus(Compact vector, double[] dicht)
    {
        var som = 0.0;
        for (var i = 0; i < vector.Termen.Length; i++) { som += vector.Gewichten[i] * dicht[vector.Termen[i]]; }
        return som;
    }

    /// <summary>Het quotumtype, één keer berekend (de animecheck is duur bij elke kandidaat).</summary>
    public string TypeVoor(string id) => _type[id];

    /// <summary>De Similar-reden: de gedeelde term met de grootste bijdrage die een code heeft; bij gelijkstand de eerste in termvolgorde.</summary>
    public string? SterksteCode(string bron, string id)
    {
        var (a, b) = (_compact[id], _compact[bron]);
        string? code = null;
        var hoogste = double.NegativeInfinity;
        for (int i = 0, j = 0; i < a.Termen.Length && j < b.Termen.Length;)
        {
            if (a.Termen[i] < b.Termen[j]) { i++; }
            else if (a.Termen[i] > b.Termen[j]) { j++; }
            else
            {
                var c = _codes[a.Termen[i]];
                var bijdrage = a.Gewichten[i++] * b.Gewichten[j++];
                if (c is not null && bijdrage > hoogste) { (hoogste, code) = (bijdrage, c); }
            }
        }

        return code;
    }

    /// <summary>Gelijk aan <see cref="Cosinus(Dictionary{string, double}, Dictionary{string, double})"/>: dezelfde producten in dezelfde volgorde.</summary>
    public static double Cosinus(Compact a, Compact b)
    {
        var som = 0.0;
        for (int i = 0, j = 0; i < a.Termen.Length && j < b.Termen.Length;)
        {
            if (a.Termen[i] < b.Termen[j]) { i++; }
            else if (a.Termen[i] > b.Termen[j]) { j++; }
            else { som += a.Gewichten[i++] * b.Gewichten[j++]; }
        }

        return som;
    }

    public static double Cosinus(Dictionary<string, double> a, Dictionary<string, double> b)
    {
        if (a.Count > b.Count) { (a, b) = (b, a); }
        var som = 0.0;
        foreach (var (kenmerk, gewicht) in a) { som += gewicht * b.GetValueOrDefault(kenmerk); }
        return som;
    }
}
