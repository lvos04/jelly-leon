using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace Jellyfin.Plugin.JellyLeon.Core.Storage;

/// <summary>
/// De enige schrijfplek van de plugin buiten de eigen mappen (F3.4.2, B03-047, ADR-0032): een gepubliceerde ondertitelkopie in
/// de interne metadatamap van één item (<c>item.GetInternalMetadataPath()</c>). Nooit in of onder een bibliotheeklocatie, nooit
/// via een symbolische koppeling, nooit overschrijven (tijdelijk bestand, fsync, hernoemen zonder overschrijven), en verwijderen
/// alleen als de inhoud byte-gelijk is aan de verwachte hoofdkopie (sha256).
/// </summary>
internal static class MetadataPublicatie
{
    public enum Uitkomst
    {
        /// <summary>Nieuw bestand geschreven.</summary>
        Geschreven,

        /// <summary>Er stond al een bestand met deze naam; niets aangeraakt.</summary>
        BestaatAl,

        /// <summary>De padbewaking weigert (storage_blocked): map in een bibliotheeklocatie, koppeling of ongeldige naam.</summary>
        Geblokkeerd,
    }

    /// <summary>
    /// Het volledige pad van <paramref name="naam"/> in <paramref name="metadataMap"/>, of null als de padbewaking weigert: een
    /// relatieve map, een naam met een mapscheiding of voorloopspunt, een symbolische koppeling in het pad (het echte pad moet
    /// gelijk zijn aan het geschreven pad), of een map in of onder een bibliotheeklocatie (zoals geschreven of na het volgen
    /// van koppelingen).
    /// </summary>
    public static string? Doel(string metadataMap, string naam, IReadOnlyList<string> bibliotheken)
    {
        ArgumentNullException.ThrowIfNull(bibliotheken);
        if (string.IsNullOrEmpty(metadataMap) || !Path.IsPathRooted(metadataMap) || string.IsNullOrEmpty(naam) || naam.Length > 255
            || naam != Path.GetFileName(naam) || naam.StartsWith('.') || naam.Contains('\\', StringComparison.Ordinal) || naam.Contains('\0', StringComparison.Ordinal))
        {
            return null;
        }

        var map = Path.GetFullPath(metadataMap).TrimEnd(Path.DirectorySeparatorChar);
        var doel = Path.Combine(map, naam);
        if (JlPaths.EchtPad(doel) != doel)
        {
            return null;
        }

        return InBibliotheek(map, bibliotheken) ? null : doel;
    }

    /// <summary>
    /// Of <paramref name="map"/> gelijk is aan of ligt onder een bibliotheeklocatie (zoals geschreven of na het volgen van
    /// koppelingen). Fail-closed: een lege lijst (bibliotheek nog niet geladen) of een onleesbare locatie telt als binnen.
    /// </summary>
    public static bool InBibliotheek(string map, IReadOnlyList<string> bibliotheken)
    {
        ArgumentNullException.ThrowIfNull(bibliotheken);
        if (bibliotheken.Count == 0)
        {
            return true;
        }

        map = Path.GetFullPath(map).TrimEnd(Path.DirectorySeparatorChar);
        foreach (var bibliotheek in bibliotheken)
        {
            if (string.IsNullOrEmpty(bibliotheek) || !Path.IsPathRooted(bibliotheek))
            {
                return true;
            }

            var tekst = Path.GetFullPath(bibliotheek).TrimEnd(Path.DirectorySeparatorChar);
            var echt = JlPaths.EchtPad(tekst) ?? tekst;
            if (map == tekst || map == echt || JlPaths.Binnen(map, tekst) || JlPaths.Binnen(map, echt))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Schrijft een nieuw bestand; een bestaand bestand blijft altijd staan (<see cref="Uitkomst.BestaatAl"/>).</summary>
    public static Uitkomst Schrijf(string metadataMap, string naam, ReadOnlySpan<byte> inhoud, IReadOnlyList<string> bibliotheken)
    {
        if (Doel(metadataMap, naam, bibliotheken) is not { } doel)
        {
            return Uitkomst.Geblokkeerd;
        }

        var map = Path.GetDirectoryName(doel)!;
        Directory.CreateDirectory(map);
        // Opnieuw na het aanmaken: een koppeling die intussen in het pad is gezet, telt alsnog.
        if (Doel(metadataMap, naam, bibliotheken) != doel)
        {
            return Uitkomst.Geblokkeerd;
        }

        if (File.Exists(doel))
        {
            return Uitkomst.BestaatAl;
        }

        var tijdelijk = Path.Combine(map, "." + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)) + ".jl.tmp");
        var opties = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            opties.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
        }

        try
        {
            using (var stroom = new FileStream(tijdelijk, opties))
            {
                stroom.Write(inhoud);
                stroom.Flush(true);
            }

            // Hernoemen zonder overschrijven (CreateNew-semantiek): een bestand dat er intussen kwam, blijft staan.
            File.Move(tijdelijk, doel, overwrite: false);
            return Uitkomst.Geschreven;
        }
        catch (IOException) when (File.Exists(doel))
        {
            return Uitkomst.BestaatAl;
        }
        finally
        {
            if (File.Exists(tijdelijk))
            {
                File.Delete(tijdelijk);
            }
        }
    }

    /// <summary>De sha256 (kleine letters) van een gepubliceerd bestand, of null als het er niet (als gewoon bestand) staat of de padbewaking weigert.</summary>
    public static string? Sha256(string metadataMap, string naam, IReadOnlyList<string> bibliotheken)
    {
        if (Doel(metadataMap, naam, bibliotheken) is not { } doel || !File.Exists(doel))
        {
            return null;
        }

        using var stroom = new FileStream(doel, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexStringLower(SHA256.HashData(stroom));
    }

    /// <summary>
    /// Verwijdert een gepubliceerd bestand alleen als de padbewaking klopt en de inhoud byte-gelijk is aan <paramref name="sha256"/>.
    /// Onwaar: niets verwijderd (ontbreekt, ander pad of andere inhoud).
    /// </summary>
    public static bool Verwijder(string metadataMap, string naam, string sha256, IReadOnlyList<string> bibliotheken)
    {
        if (Sha256(metadataMap, naam, bibliotheken) is not { } gemeten || !string.Equals(gemeten, sha256, StringComparison.Ordinal))
        {
            return false;
        }

        File.Delete(Doel(metadataMap, naam, bibliotheken)!);
        return true;
    }
}
