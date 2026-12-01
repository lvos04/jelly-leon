using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Storage;

namespace Jellyfin.Plugin.JellyLeon.Core.Kenmerken;

/// <summary>De kenmerken van één bestand, of de stand <c>nog_niet_beschikbaar</c> (dan is er een bestandspas aangevraagd).</summary>
/// <param name="Stand"><c>beschikbaar</c> of <c>nog_niet_beschikbaar</c>.</param>
/// <param name="Kenmerken">De kenmerken uit de cache (audio, cues, sporen); null als ze er nog niet zijn.</param>
internal sealed record Kenmerkuitkomst(string Stand, JsonObject? Kenmerken);

/// <summary>Waar de dienst een bestandspas aanvraagt: de wachtrij van de planner (<c>Core.Planner.BatchWachtrij</c>, S-G1-36).</summary>
internal interface IBestandspasAanvragen
{
    /// <summary>Vraagt één pas aan. Een tweede aanvraag voor hetzelfde bestand is dezelfde aanvraag; <c>false</c> als de lijst vol is.</summary>
    bool VraagAan(string mediapad, string afnemer);

    /// <summary>
    /// Vraagt een fase van de beeldpas van F6 aan (<paramref name="jobType"/> <c>segments.tail_keyframes</c> of
    /// <c>segments.window_video</c>; staart vanaf <paramref name="van"/> s); <c>false</c> als dat niet kan.
    /// </summary>
    bool VraagBeeldAan(string mediapad, double van, string jobType) => false;
}

/// <summary>
/// De dienst waar modules de kenmerken van een bestand opvragen (B03-018 deel b, ADR-0017 punt 4; S-G1-34). Hij leest
/// alleen de featurecache van de werker (<c>&lt;cache&gt;/jelly-leon/bestandspas/&lt;sha256 van het pad&gt;.json</c>) en
/// van het mediabestand alleen <c>stat</c>: grootte en mtime moeten gelijk zijn aan de vastgelegde vingerafdruk. Ontbreekt
/// de invoer, is ze beschadigd of hoort ze bij een oudere versie van het bestand, dan vraagt hij een pas aan en geeft hij
/// <c>nog_niet_beschikbaar</c>. Hij start nooit zelf een tool en schrijft nergens.
/// </summary>
internal sealed class Bestandskenmerken
{
    public const int Versie = 3; // zelfde als jl_werker.bestandspas.VERSIE

    /// <summary>Versie van de beeldpas-cache (<c>jl_werker.beeldpas.VERSIE</c>).</summary>
    public const int BeeldVersie = 2;

    /// <summary>Groter dan dit leest de dienst een cachebestand niet (zelfde grens als de werker).</summary>
    public const long MaxBestand = 64L * 1024 * 1024;

    private static readonly string[] _afnemers = ["F3", "F4", "F6"];

    private readonly string _map;
    private readonly string _beeldMap;
    private readonly IBestandspasAanvragen _aanvragen;

    public Bestandskenmerken(JlPaths paden, IBestandspasAanvragen aanvragen)
        : this(Path.Combine(paden.CacheRoot, "bestandspas"), aanvragen)
    {
    }

    internal Bestandskenmerken(string map, IBestandspasAanvragen aanvragen)
    {
        _map = map;
        _beeldMap = Path.Combine(Path.GetDirectoryName(map) ?? map, "beeldpas");
        _aanvragen = aanvragen;
    }

    /// <summary>De naam van de cache-invoer: sha256 (kleine letters) van het pad in UTF-8, zoals <c>jl_werker.bestandspas.sleutel</c>.</summary>
    public static string Sleutel(string mediapad) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(mediapad)));

    /// <summary>Het cachebestand van <paramref name="mediapad"/> (alleen voor metadata; lezen gaat via <see cref="Vraag"/>).</summary>
    public FileInfo Cachebestand(string mediapad) => new(Path.Combine(_map, Sleutel(mediapad) + ".json"));

    /// <summary>Het beeldpas-cachebestand van <paramref name="mediapad"/> (alleen metadata).</summary>
    public FileInfo Beeldbestand(string mediapad) => new(Path.Combine(_beeldMap, Sleutel(mediapad) + ".json"));

    /// <summary>
    /// De beeldkenmerken van F6 (S-G2-44) voor een staart vanaf <paramref name="van"/> s, of null; dan is de beeldpas
    /// aangevraagd. Een invoer voor een ander staartbegin telt als ontbrekend. De pas loopt in twee fasen (S-G4-17): zonder
    /// invoer eerst <c>segments.tail_keyframes</c>; staat alleen de staart er (<c>fase: staart</c>), dan <c>segments.window_video</c>.
    /// </summary>
    public JsonObject? VraagBeeld(string mediapad, double van)
    {
        ArgumentNullException.ThrowIfNull(mediapad);
        if (!Path.IsPathFullyQualified(mediapad) || mediapad.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("Een mediapad is absoluut.", nameof(mediapad));
        }

        var bestand = new FileInfo(mediapad);
        if (!bestand.Exists)
        {
            return null;
        }

        var kenmerken = Lees(mediapad, bestand, _beeldMap, BeeldVersie);
        var zelfde = kenmerken?["van_s"]?.GetValueKind() == JsonValueKind.Number && kenmerken["van_s"]!.GetValue<double>() == van;
        if (zelfde && kenmerken!["fase"] is null)
        {
            return kenmerken;
        }

        _aanvragen.VraagBeeldAan(mediapad, van, zelfde ? Planner.BatchTaak.BeeldJob : Planner.BatchTaak.StaartJob);
        return null;
    }

    /// <summary>De kenmerken van <paramref name="mediapad"/> voor module-functie <paramref name="afnemer"/> (F3, F4 of F6).</summary>
    public Kenmerkuitkomst Vraag(string mediapad, string afnemer)
    {
        ArgumentNullException.ThrowIfNull(mediapad);
        if (!_afnemers.Contains(afnemer, StringComparer.Ordinal))
        {
            throw new ArgumentException("Onbekende afnemer.", nameof(afnemer));
        }

        if (!Path.IsPathFullyQualified(mediapad) || mediapad.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("Een mediapad is absoluut.", nameof(mediapad));
        }

        var bestand = new FileInfo(mediapad);
        if (!bestand.Exists)
        {
            return new("nog_niet_beschikbaar", null);
        }

        if (Lees(mediapad, bestand, _map, Versie) is { } kenmerken)
        {
            return new("beschikbaar", kenmerken);
        }

        _aanvragen.VraagAan(mediapad, afnemer);
        return new("nog_niet_beschikbaar", null);
    }

    private static JsonObject? Lees(string mediapad, FileInfo bestand, string map, int versie)
    {
        var sleutel = Sleutel(mediapad);
        var doel = new FileInfo(Path.Combine(map, sleutel + ".json"));
        try
        {
            if (!doel.Exists || doel.LinkTarget is not null || doel.Length > MaxBestand)
            {
                return null;
            }

            using var stroom = doel.OpenRead();
            if (JsonNode.Parse(stroom) is not JsonObject invoer
                || invoer["versie"]?.GetValueKind() != JsonValueKind.Number || invoer["versie"]!.GetValue<long>() != versie
                || invoer["sleutel"]?.GetValueKind() != JsonValueKind.String || invoer["sleutel"]!.GetValue<string>() != sleutel
                || invoer["grootte"]?.GetValueKind() != JsonValueKind.Number || invoer["grootte"]!.GetValue<long>() != bestand.Length
                || invoer["mtime_ns"]?.GetValueKind() != JsonValueKind.Number
                || invoer["mtime_ns"]!.GetValue<long>() / 100 != (bestand.LastWriteTimeUtc - DateTime.UnixEpoch).Ticks
                || invoer["kenmerken"] is not JsonObject kenmerken)
            {
                return null;
            }

            return (JsonObject)kenmerken.DeepClone();
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException or JsonException or FormatException
            or InvalidOperationException or OverflowException)
        {
            // Weggooibare cache: een onleesbare invoer is opnieuw rekenen, geen fout.
            return null;
        }
    }
}
