using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Errors;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments;

/// <summary>Een terugkerend fragment zonder type (B03-074): blijft intern tot een editor de familie een type geeft of haar negeert.</summary>
internal sealed record Fragment(long Start, long Einde, string Familie);

/// <summary>Een lid van een familie in ticks: dit stuk van dit item.</summary>
internal sealed record FamilieLid(Guid ItemId, long Start, long Einde);

/// <summary>
/// Een familie van terugkerende fragmenten in één serie (BOUWPLAN F6.5.4, routes 7 en 8). <paramref name="Rol"/> is de rol die
/// de detectie vond; <paramref name="Label"/> de keuze van een editor (null = automatisch). Alleen een editor zet een label.
/// </summary>
internal sealed record Familie(string FamilieId, Guid Bibliotheek, Guid Serie, string Rol, string? Label, FamilieLid[] Leden)
{
    [JsonIgnore]
    public string Effectief => Label ?? Rol;

    [JsonIgnore]
    public string Etag => "\"" + SegmentGegevens.Hash(SegmentsModule.Schrijf(this)) + "\"";
}

internal sealed record Tijdvak(MediaSegmentType Type, long Start, long Einde, string Bron, double Zekerheid)
{
    [JsonIgnore]
    public bool Publiceerbaar => Bron is "manual" or "confirmed" ||
        (Bron != "hint" && Zekerheid >= (Type == MediaSegmentType.Intro ? .80 : .85));
}

internal sealed record SegmentItem(
    Guid ItemId, Guid Bibliotheek, Guid? Serie, int? Seizoen, int? Aflevering, long Duur,
    long Mtime, string? Herkomst, Tijdvak[] Kandidaten, bool Bevestigd = false, bool Wees = false, bool Heruitlijnen = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Tijdvak[]? Afgewezen = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long[][]? Beschermd = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Fragment[]? Terugkerend = null)
{
    /// <summary>
    /// Regel 6 van F6.3.4 voor de publiceerbare set: lengtegrenzen per type en geen overslaanbaar segment (alles behalve
    /// Preview) dat een beschermd interval raakt. Faalt één regel, dan blijft de vorige gepubliceerde set staan.
    /// </summary>
    public bool Veilig(IEnumerable<Tijdvak> doel) => doel.All(v =>
        (v.Einde - v.Start) is var lengte && lengte >= (v.Type switch
        {
            MediaSegmentType.Outro => 10, MediaSegmentType.Preview => 3, _ => 5,
        }) * TimeSpan.TicksPerSecond && lengte <= (v.Type switch
        {
            MediaSegmentType.Intro => 180, MediaSegmentType.Recap => 300, _ => long.MaxValue / TimeSpan.TicksPerSecond,
        }) * TimeSpan.TicksPerSecond && (v.Type == MediaSegmentType.Preview ||
            Beschermd?.Any(b => Math.Min(b[1], v.Einde) > Math.Max(b[0], v.Start)) != true));

    /// <summary>Of een detectie een door een mens afgewezen vak van hetzelfde type raakt (IoU ≥ 0,5, zoals de meetlat).</summary>
    public bool IsAfgewezen(Tijdvak vak) => Afgewezen?.Any(a => a.Type == vak.Type &&
        2 * Math.Max(0, Math.Min(a.Einde, vak.Einde) - Math.Max(a.Start, vak.Start)) >=
        Math.Max(a.Einde, vak.Einde) - Math.Min(a.Start, vak.Start)) == true;

    public void Controleer()
    {
        if (ItemId == Guid.Empty || Bibliotheek == Guid.Empty || Serie == Guid.Empty || Duur <= 0 ||
            Mtime < 0 || Seizoen < 0 || Aflevering < 0 || (Herkomst is not null &&
            (Herkomst.Length != 64 || !Herkomst.All(char.IsAsciiHexDigit))) || Kandidaten is null || Kandidaten.Length > 2048 ||
            Afgewezen is { Length: > 2048 } || Beschermd is { Length: > 64 } || Terugkerend is { Length: > 256 } ||
            Terugkerend?.Any(f => f is null || f.Start < 0 || f.Start >= f.Einde || f.Einde > Duur || f.Familie is not { Length: 32 }) == true ||
            Beschermd?.Any(b => b is not { Length: 2 } || b[0] < 0 || b[0] >= b[1] || b[1] > Duur) == true)
        {
            throw Fouten.Validatie(("item", "invalid_item", "Ongeldige itemgegevens."));
        }

        ControleerVakken(Duur, Kandidaten);
        foreach (var vak in Afgewezen ?? [])
        {
            // Afgewezen detecties mogen elkaar overlappen; elk vak op zich moet geldig zijn.
            ControleerVakken(Duur, [vak]);
        }
    }

    internal static void ControleerVakken(long duur, IEnumerable<Tijdvak> vakken)
    {
        long einde = 0;
        foreach (var vak in vakken)
        {
            if (vak is null || vak.Type is not (MediaSegmentType.Intro or MediaSegmentType.Outro or
                MediaSegmentType.Recap or MediaSegmentType.Preview or MediaSegmentType.Commercial))
            {
                throw Fouten.Validatie(("segments", "unknown_type", "Onbekend segmenttype."));
            }

            if (vak.Start < einde || vak.Start >= vak.Einde || vak.Einde > duur ||
                !double.IsFinite(vak.Zekerheid) || vak.Zekerheid is < 0 or > 1 ||
                vak.Bron is not ("chapter" or "detected" or "manual" or "confirmed" or "hint" or "propagated"))
            {
                throw Fouten.Validatie(("segments", "invalid_interval", "Controleer duur, volgorde, overlap, bron en zekerheid."));
            }

            einde = vak.Einde;
        }
    }
}

internal static class SegmentGegevens
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter<MediaSegmentType>(allowIntegerValues: false) },
    };

    public static string Hash(string inhoud) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(inhoud)));

    public static Tijdvak[] UitHoofdstukken(IEnumerable<(long Start, string? Naam)> hoofdstukken, long duur)
    {
        var grenzen = hoofdstukken.Where(h => h.Start >= 0 && h.Start < duur).OrderBy(h => h.Start).ToArray();
        var uit = new List<Tijdvak>();
        for (var i = 0; i < grenzen.Length; i++)
        {
            var type = Signalen.HoofdstukSignalen.Type(grenzen[i].Naam) ?? MediaSegmentType.Unknown;
            var einde = i + 1 < grenzen.Length ? grenzen[i + 1].Start : duur;
            // Een titel wijst alleen het eigen hoofdstuk aan. Ook onbekende hoofdstukken begrenzen het vorige.
            if (type != MediaSegmentType.Unknown && einde > grenzen[i].Start && (i == 0 || grenzen[i - 1].Start != grenzen[i].Start))
            {
                uit.Add(new Tijdvak(type, grenzen[i].Start, einde, "chapter", .9));
            }
        }

        return uit.ToArray();
    }
}
