using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.IO;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>Wat de publicatie van één item weet (B03-047): de interne metadatamap, de videonaam en de sporen.</summary>
/// <param name="Id">Het item.</param>
/// <param name="MetadataMap">De uitkomst van <c>item.GetInternalMetadataPath()</c>.</param>
/// <param name="VideoNaam">De bestandsnaam van de video zonder extensie.</param>
/// <param name="ExternInMediamap">Het aantal externe ondertitelsporen buiten de metadatamap: die houden hun index.</param>
/// <param name="Sporen">Het totaal aantal sporen (Jellyfin-indexen 0 tot Sporen).</param>
/// <param name="MenselijkeNl">Het aantal NL-ondertitelsporen dat niet van Jelly Leon is.</param>
internal sealed record PublicatieItem(Guid Id, string MetadataMap, string VideoNaam, int ExternInMediamap, int Sporen, int MenselijkeNl);

/// <summary>De server zoals de ondertitelpublicatie hem ziet. Alleen lezen, plus één refresh in <c>ValidationOnly</c>.</summary>
internal interface IPublicatieServer
{
    /// <summary>Gets de wortel van alle interne metadatamappen (<c>InternalMetadataPath</c>).</summary>
    string MetadataWortel { get; }

    /// <summary>Het item van een videobestand, of null als de bibliotheek het niet (meer) kent.</summary>
    PublicatieItem? Item(string videoPad);

    /// <summary>Of het item nog bestaat.</summary>
    bool Bestaat(Guid item);

    /// <summary>De onthouden audio- en ondertitelindexen van alle gebruikers voor dit item (alleen lezen).</summary>
    IReadOnlyList<int?> OnthoudenKeuzes(Guid item);

    /// <summary>Zet een refresh van het item in de wachtrij met <c>MetadataRefreshMode.ValidationOnly</c> (UG-GEM-21).</summary>
    void Ververs(Guid item);
}

/// <summary>
/// De echte server (ADR-0032): leest de bibliotheek, de sporen en de onthouden spoorkeuzes, en zet als enige schrijvende
/// aanroep een refresh in <c>ValidationOnly</c> in de wachtrij: geen online metadata, geen ondertiteldownloads, geen
/// beelden. Schrijft nooit gebruikersgegevens (beleid <c>hold</c>, BG-21).
/// </summary>
internal sealed class JellyfinPublicatieServer(ILibraryManager bibliotheek, IMediaSourceManager bronnen, IUserManager gebruikers,
    IUserDataManager gebruikersdata, IProviderManager providers, IFileSystem bestanden, IServerApplicationPaths paden) : IPublicatieServer
{
    public string MetadataWortel => paden.InternalMetadataPath;

    public PublicatieItem? Item(string videoPad)
    {
        if (bibliotheek.FindByPath(videoPad, false) is not MediaBrowser.Controller.Entities.Video video)
        {
            return null;
        }

        var map = video.GetInternalMetadataPath();
        var sporen = bronnen.GetMediaStreams(video.Id);
        var ondertitels = sporen.Where(s => s.Type == MediaStreamType.Subtitle).ToList();
        bool Eigen(MediaStream s) => s.Path is { } p && Core.Storage.JlPaths.Binnen(p, map) && OndertitelInventaris.IsEigen(Path.GetFileName(p));
        return new PublicatieItem(video.Id, map, Path.GetFileNameWithoutExtension(videoPad),
            ondertitels.Count(s => s.IsExternal && (s.Path is null || !Core.Storage.JlPaths.Binnen(s.Path, map))),
            sporen.Count,
            ondertitels.Count(s => !Eigen(s) && OndertitelInventaris.IsNl(s.Language ?? string.Empty)));
    }

    public bool Bestaat(Guid item) => bibliotheek.GetItemById(item) is not null;

    public IReadOnlyList<int?> OnthoudenKeuzes(Guid item)
    {
        if (bibliotheek.GetItemById(item) is not { } basis)
        {
            return [];
        }

        var keuzes = new List<int?>();
        foreach (var gebruiker in gebruikers.GetUsers())
        {
            if (gebruikersdata.GetUserData(gebruiker, basis) is { } data)
            {
                keuzes.Add(data.AudioStreamIndex);
                keuzes.Add(data.SubtitleStreamIndex);
            }
        }

        return keuzes;
    }

    public void Ververs(Guid item) => providers.QueueRefresh(item, new MetadataRefreshOptions(new DirectoryService(bestanden))
    {
        MetadataRefreshMode = MetadataRefreshMode.ValidationOnly,
        ImageRefreshMode = MetadataRefreshMode.ValidationOnly,
        ReplaceAllMetadata = false,
        ReplaceAllImages = false,
    }, RefreshPriority.Normal);
}
