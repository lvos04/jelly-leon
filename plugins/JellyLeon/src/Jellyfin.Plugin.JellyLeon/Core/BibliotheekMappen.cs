using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Configuration;

namespace Jellyfin.Plugin.JellyLeon.Core;

/// <summary>De mediamappen volgens de officiële bibliotheek-API van de server (alleen lezen).</summary>
internal sealed class BibliotheekMappen : IMediaMappen
{
    private readonly ILibraryManager _bibliotheek;

    public BibliotheekMappen(ILibraryManager bibliotheek)
    {
        _bibliotheek = bibliotheek;
    }

    public IReadOnlyList<string> Paden()
    {
        try
        {
            return _bibliotheek.GetVirtualFolders()
                .SelectMany(m => m.Locations ?? [])
                .Where(p => !string.IsNullOrEmpty(p))
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }
        catch (InvalidOperationException)
        {
            // De bibliotheek is nog niet klaar met opstarten: dan is de stand onbekend, niet "goed".
            return [];
        }
    }

    public IReadOnlyList<string> SchrijvendeOpties()
    {
        try
        {
            var opties = _bibliotheek.GetVirtualFolders().Select(m => m.LibraryOptions).OfType<LibraryOptions>().ToList();
            var aan = new List<string>();
            Voeg("SaveLocalMetadata", opties.Any(o => o.SaveLocalMetadata));
            Voeg("SaveSubtitlesWithMedia", opties.Any(o => o.SaveSubtitlesWithMedia));
            Voeg("SaveTrickplayWithMedia", opties.Any(o => o.SaveTrickplayWithMedia));
            Voeg("SaveLyricsWithMedia", opties.Any(o => o.SaveLyricsWithMedia));
            Voeg("MetadataSavers", opties.Any(o => o.MetadataSavers is { Length: > 0 }));
            return aan;

            void Voeg(string naam, bool waar)
            {
                if (waar)
                {
                    aan.Add(naam);
                }
            }
        }
        catch (InvalidOperationException)
        {
            return [];
        }
    }
}
