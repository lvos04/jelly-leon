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

/// <summary>Waar de dienst een bestandspas aanvraagt; de planner (S-G1-36) haalt de aanvragen op en geeft ze aan de werker.</summary>
internal interface IBestandspasAanvragen
{
    /// <summary>Vraagt één pas aan. Een tweede aanvraag voor hetzelfde bestand is dezelfde aanvraag; <c>false</c> als de lijst vol is.</summary>
    bool VraagAan(string mediapad, string afnemer);
}

/// <summary>
/// De aanvragen van dit moment, alleen in het geheugen (geen pad in een log of database), elk bestand één keer en hooguit
/// <see cref="Max"/> tegelijk. Tot de wachtrij van de planner er is (S-G1-36) neemt niemand ze af: er draait dan ook niets.
/// </summary>
internal sealed class BestandspasWachtrij : IBestandspasAanvragen
{
    public const int Max = 10_000;

    private readonly object _slot = new();
    private readonly Queue<(string Pad, string Afnemer)> _rij = new();
    private readonly HashSet<string> _gevraagd = new(StringComparer.Ordinal);

    public int Aantal
    {
        get
        {
            lock (_slot)
            {
                return _rij.Count;
            }
        }
    }

    public bool VraagAan(string mediapad, string afnemer)
    {
        lock (_slot)
        {
            if (_gevraagd.Contains(mediapad))
            {
                return true;
            }

            if (_rij.Count >= Max)
            {
                return false;
            }

            _gevraagd.Add(mediapad);
            _rij.Enqueue((mediapad, afnemer));
            return true;
        }
    }

    /// <summary>De oudste aanvraag; <c>false</c> als er geen is.</summary>
    public bool ProbeerNeem(out string mediapad, out string afnemer)
    {
        lock (_slot)
        {
            if (_rij.TryDequeue(out var aanvraag))
            {
                _gevraagd.Remove(aanvraag.Pad);
                (mediapad, afnemer) = aanvraag;
                return true;
            }

            (mediapad, afnemer) = (string.Empty, string.Empty);
            return false;
        }
    }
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
    public const int Versie = 1;

    /// <summary>Groter dan dit leest de dienst een cachebestand niet (zelfde grens als de werker).</summary>
    public const long MaxBestand = 64L * 1024 * 1024;

    private static readonly string[] _afnemers = ["F3", "F4", "F6"];

    private readonly string _map;
    private readonly IBestandspasAanvragen _aanvragen;

    public Bestandskenmerken(JlPaths paden, IBestandspasAanvragen aanvragen)
        : this(Path.Combine(paden.CacheRoot, "bestandspas"), aanvragen)
    {
    }

    internal Bestandskenmerken(string map, IBestandspasAanvragen aanvragen)
    {
        _map = map;
        _aanvragen = aanvragen;
    }

    /// <summary>De naam van de cache-invoer: sha256 (kleine letters) van het pad in UTF-8, zoals <c>jl_werker.bestandspas.sleutel</c>.</summary>
    public static string Sleutel(string mediapad) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(mediapad)));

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

        if (Lees(mediapad, bestand) is { } kenmerken)
        {
            return new("beschikbaar", kenmerken);
        }

        _aanvragen.VraagAan(mediapad, afnemer);
        return new("nog_niet_beschikbaar", null);
    }

    private JsonObject? Lees(string mediapad, FileInfo bestand)
    {
        var sleutel = Sleutel(mediapad);
        var doel = new FileInfo(Path.Combine(_map, sleutel + ".json"));
        try
        {
            if (!doel.Exists || doel.LinkTarget is not null || doel.Length > MaxBestand)
            {
                return null;
            }

            using var stroom = doel.OpenRead();
            if (JsonNode.Parse(stroom) is not JsonObject invoer
                || invoer["versie"]?.GetValueKind() != JsonValueKind.Number || invoer["versie"]!.GetValue<long>() != Versie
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
