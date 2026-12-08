using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Jellyfin.Plugin.JellyLeon.Core.Storage;

/// <summary>
/// De padgrens van de opnamemap van de DVR (B03-012): een eigen, schrijfbare map die nooit in, onder of boven een mediamap
/// van de bibliotheek ligt (mediamappen zijn alleen-lezen gekoppeld). Alles volgt echte paden (symbolische koppelingen
/// opgelost). Verwijderen mag alleen een gewoon bestand dat rechtstreeks in de opnamemap staat.
/// </summary>
internal static class Opnamemap
{
    /// <summary>Waarom een pad als opnamemap is geweigerd; <see cref="Ok"/> betekent toegestaan.</summary>
    public enum Uitslag
    {
        /// <summary>Toegestaan.</summary>
        Ok,

        /// <summary>Geen absoluut pad, de wortel, of een koppelingslus.</summary>
        Ongeldig,

        /// <summary>Gelijk aan, in of onder een mediamap (ook na het volgen van koppelingen, of bij onbekende mediamappen).</summary>
        InMediamap,

        /// <summary>De map bevat een mediamap: opruimen of schrijven zou de bibliotheek kunnen raken.</summary>
        BovenMediamap,
    }

    /// <summary>Toetst <paramref name="pad"/> tegen de mediamappen; schrijft niets en maakt niets aan.</summary>
    public static Uitslag Toets(string pad, IReadOnlyList<string> mediamappen)
    {
        ArgumentNullException.ThrowIfNull(mediamappen);
        if (string.IsNullOrEmpty(pad) || pad.Contains('\0', StringComparison.Ordinal) || !Path.IsPathRooted(pad)
            || pad.Split('/', '\\').Contains(".."))
        {
            // Een '..' wordt lexicaal opgelost vóór koppelingen gevolgd zijn, en kan dan buiten de toets om in een mediamap uitkomen.
            return Uitslag.Ongeldig;
        }

        var tekst = Path.GetFullPath(pad).TrimEnd(Path.DirectorySeparatorChar);
        var echt = JlPaths.EchtPad(tekst);
        if (tekst.Length == 0 || echt is null || echt.Length <= 1)
        {
            return Uitslag.Ongeldig;
        }

        echt = echt.TrimEnd(Path.DirectorySeparatorChar);
        if (MetadataPublicatie.InBibliotheek(tekst, mediamappen) || MetadataPublicatie.InBibliotheek(echt, mediamappen))
        {
            return Uitslag.InMediamap;
        }

        foreach (var media in mediamappen)
        {
            var m = Path.GetFullPath(media).TrimEnd(Path.DirectorySeparatorChar);
            var mEcht = (JlPaths.EchtPad(m) ?? m).TrimEnd(Path.DirectorySeparatorChar);
            if (JlPaths.Binnen(m, echt) || JlPaths.Binnen(mEcht, echt))
            {
                return Uitslag.BovenMediamap;
            }
        }

        return Uitslag.Ok;
    }

    /// <summary>Maakt de map aan (alleen na een toegestane <see cref="Toets"/>) en bewijst met een tijdelijk bestand dat er te schrijven valt.</summary>
    public static bool ProbeerSchrijfbaar(string pad)
    {
        var probe = Path.Combine(pad, "." + Guid.NewGuid().ToString("N") + ".jl.probe");
        try
        {
            Directory.CreateDirectory(pad);
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return true;
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>De totale grootte van de gewone bestanden in de map (symbolische koppelingen tellen niet mee); een ontbrekende map is 0.</summary>
    public static long Grootte(string map)
    {
        if (!Directory.Exists(map))
        {
            return 0;
        }

        var opties = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        long totaal = 0;
        foreach (var bestand in new DirectoryInfo(map).EnumerateFiles("*", opties))
        {
            totaal += bestand.Length;
        }

        return totaal;
    }

    /// <summary>Het vaste pad van het opnamebestand van één opname.</summary>
    public static string BestandsPad(string map, string opnameId) => Path.Combine(map, opnameId + ".ts");

    /// <summary>
    /// Verwijdert één eigen opnamebestand. Alleen als de opnamemap zelf toegestaan is, het bestand rechtstreeks in die map
    /// staat (geen submap, geen koppeling, geen koppeling in het pad) en een gewoon bestand is. Onwaar: niets verwijderd.
    /// </summary>
    public static bool Verwijder(string map, string bestand, IReadOnlyList<string> mediamappen)
    {
        if (Toets(map, mediamappen) != Uitslag.Ok || string.IsNullOrEmpty(bestand) || !Path.IsPathRooted(bestand))
        {
            return false;
        }

        var volledig = Path.GetFullPath(bestand);
        var kaal = Path.GetFullPath(map).TrimEnd(Path.DirectorySeparatorChar);
        if (Path.GetDirectoryName(volledig) != kaal || JlPaths.EchtPad(volledig) != volledig || JlPaths.EchtPad(kaal) != kaal
            || new FileInfo(volledig).LinkTarget is not null || !File.Exists(volledig))
        {
            return false;
        }

        File.Delete(volledig);
        return true;
    }
}
