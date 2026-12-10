using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>
/// Inventaris van de ondertitelsporen per item via de officiële server-API (ILibraryManager, IMediaSourceManager).
/// Alleen lezen: de enige schrijfactie is subtitles.db. Opent geen mediabestand; van een extern spoor leest hij alleen
/// grootte en mtime voor de <c>track_key</c>.
/// </summary>
internal sealed class OndertitelInventaris(
    ILibraryManager bibliotheek, IUserManager gebruikers, IMediaSourceManager bronnen, IMediaMappen media, MediaGuardClient mediaGuard, SubtitlesModule module,
    ISessionManager sessies)
{
    public const int MaxLimit = 200;
    private const int Pagina = 128;

    /// <summary>De bestandsmarkering waarmee F3 zijn gepubliceerde kopieën herkent (F3.4.1).</summary>
    private static readonly (string Markering, string Herkomst)[] _eigen =
        [(".Machinevertaling.", "jelly_leon_machine"), (".Gesynchroniseerd.", "jelly_leon_sync")];

    private static readonly string[] _nl = ["nl", "nld", "dut", "dutch", "nederlands"];

    /// <summary>
    /// Zet de sporen van één item om naar de inventaris. De ingebedde index is de Jellyfin-index min het aantal externe
    /// ondertitelsporen, die Jellyfin vooraan zet (plan §10.12, FFProbeVideoInfo); externe audio staat achteraan.
    /// </summary>
    public static IReadOnlyList<Spoor> Sporen(IReadOnlyList<MediaStream> stromen, IReadOnlyList<string> bibliotheekMappen)
    {
        var ondertitels = stromen.Where(s => s.Type == MediaStreamType.Subtitle).OrderBy(s => s.Index).ToList();
        var externen = ondertitels.Count(s => s.IsExternal);
        return ondertitels.Select(s =>
        {
            var sleutel = s.IsExternal ? ExternSleutel(s.Path) : StreamKey.Ingebed(s.Index - externen, s.Codec, s.Language, s.Channels, s.Title);
            return new Spoor(sleutel, s.Index, s.IsTextSubtitleStream ? "text" : "image", string.IsNullOrEmpty(s.Language) ? "und" : s.Language,
                Vlaggen(s), Herkomst(s, bibliotheekMappen));
        }).ToList();
    }

    /// <summary>
    /// De ondertitelsporen van een video voor F4 niveau 3 (sleutel zoals <see cref="Sporen"/>, het pad alleen bij een extern spoor). Beeldondertitels en
    /// WebVTT (E-002) krijgen hun eigen soort; alleen <c>text</c> wordt gemeten.
    /// </summary>
    public static IReadOnlyList<KwaliteitOndertitel> KwaliteitOndertitels(IEnumerable<MediaStream> stromen)
    {
        var ondertitels = stromen.Where(s => s.Type == MediaStreamType.Subtitle).OrderBy(s => s.Index).ToList();
        var externen = ondertitels.Count(s => s.IsExternal);
        return ondertitels.Select(s => new KwaliteitOndertitel(
            s.IsExternal ? ExternSleutel(s.Path) : StreamKey.Ingebed(s.Index - externen, s.Codec, s.Language, s.Channels, s.Title),
            s.Language,
            s.IsForced,
            s.IsDefault,
            !s.IsTextSubtitleStream ? "image" : s.Codec is "webvtt" || Path.GetExtension(s.Path ?? string.Empty).Equals(".vtt", StringComparison.OrdinalIgnoreCase) ? "webvtt" : "text",
            s.IsExternal ? s.Path : null)).ToList();
    }

    public static bool IsNl(string taal) =>
        _nl.Contains(taal, StringComparer.OrdinalIgnoreCase) || taal.StartsWith("nl-", StringComparison.OrdinalIgnoreCase);

    /// <summary>Of de gebruiker het item mag zien (dezelfde controle als route 1; bibliotheek- en ouderlijk toezicht van de server).</summary>
    public bool MagZien(Guid id, Guid gebruiker) =>
        gebruiker != Guid.Empty && gebruikers.GetUserById(gebruiker) is { } account && bibliotheek.GetItemById<Video>(id, account) is not null;

    /// <summary>N4: of de gebruiker de bibliotheek of serie (het bereik van een woordenlijst) mag zien; dezelfde servercontrole als <see cref="MagZien"/>.</summary>
    public bool MagBereikZien(Guid id, Guid gebruiker) =>
        gebruiker != Guid.Empty && gebruikers.GetUserById(gebruiker) is { } account && bibliotheek.GetItemById<BaseItem>(id, account) is not null;

    /// <summary>GET /media/v1/subtitles/items/{itemId}: alleen een item dat de aanvrager mag zien, anders 404.</summary>
    public JsonObject Item(Guid id, Guid gebruiker, DateTimeOffset nu)
    {
        var account = gebruiker == Guid.Empty ? null : gebruikers.GetUserById(gebruiker);
        var video = account is null ? null : bibliotheek.GetItemById<Video>(id, account);
        if (video is null)
        {
            throw Fouten.NietGevonden();
        }

        var bib = bibliotheek.GetCollectionFolders(video).Select(f => f.Id).FirstOrDefault();
        var (sporen, besluit) = Inventariseer(video, bib, media.Paden(), Kijkt(), nu);
        return new JsonObject
        {
            ["item_id"] = id,
            ["nl_status"] = besluit.Status,
            ["reason_nl"] = besluit.Reden,
            ["wait_until"] = besluit.WachtTot is { } tot ? Core.Outbox.Outbox.Iso(tot) : null,
            ["tracks"] = new JsonArray(sporen.Select(s => (JsonNode)s.Json()).ToArray()),
            ["translations"] = new JsonArray(),
            ["engine"] = "uit",
            ["mediaguard"] = new JsonObject
            {
                ["state"] = MgStand(),
                ["subtitle_source"] = BronNaam(mediaGuard.Ondertitels),
                ["searched_at"] = besluit.ZochtOp is { } op ? Core.Outbox.Outbox.Iso(op) : null,
            },
            ["updated_at"] = Core.Outbox.Outbox.Iso(nu),
        };
    }

    /// <summary>
    /// GET /media/v1/subtitles/coverage: een volledige inventaris van de gekozen bibliotheken, bewaard in subtitles.db.
    /// shortcut: leest alle items bij elke aanroep; bij grote bibliotheken incrementeel via ItemUpdated maken (S-G3-07).
    /// </summary>
    public JsonObject Dekking(Guid? bibliotheekId, int start, int limit, DateTimeOffset nu)
    {
        var mappen = bibliotheek.GetVirtualFolders()
            .Where(f => Guid.TryParse(f.ItemId, out var b) && (bibliotheekId is null || b == bibliotheekId))
            .OrderBy(f => f.ItemId, StringComparer.Ordinal).ToList();
        var alle = media.Paden();
        var kijkt = Kijkt();
        var items = new JsonArray();
        var wachtrij = 0;
        foreach (var map in mappen.Skip(start).Take(limit))
        {
            var bib = Guid.Parse(map.ItemId);
            var tel = new Dictionary<string, int>(StringComparer.Ordinal);
            var totaal = 0;
            foreach (var video in Videos(bib))
            {
                var (sporen, besluit) = Inventariseer(video, bib, alle, kijkt, nu);
                totaal++;
                var vak = besluit.Status switch
                {
                    "menselijk_aanwezig" => "nl_menselijk",
                    "machine_gepubliceerd" => "nl_machine",
                    "wacht_op_mediaguard" => "wacht_op_mg",
                    "in_wachtrij" => "in_wachtrij",
                    _ => sporen.Any(s => s.Herkomst is "ingebed" or "extern_media") ? "beeldondertitel" : "geen_bron",
                };
                tel[vak] = tel.GetValueOrDefault(vak) + 1;
            }

            module.RuimOp(bib, nu);
            wachtrij += tel.GetValueOrDefault("in_wachtrij");
            var rij = new JsonObject { ["library_id"] = bib, ["name"] = map.Name, ["items_total"] = totaal };
            foreach (var vak in new[] { "nl_menselijk", "nl_machine", "te_beoordelen", "afgekeurd", "geen_bron", "beeldondertitel", "wacht_op_mg", "wacht_op_spoorkeuze", "andere_versie", "in_wachtrij" })
            {
                rij[vak] = tel.GetValueOrDefault(vak);
            }

            items.Add(rij);
        }

        var volgende = start + limit < mappen.Count ? (start + limit).ToString(CultureInfo.InvariantCulture) : null;
        return new JsonObject
        {
            ["items"] = items,
            // De schatting in uren volgt met de werkertaken (S-G3-05); onbekend is null, nooit 0.
            ["backlog"] = new JsonObject { ["items"] = wachtrij, ["estimate_hours"] = null, ["label"] = "schatting; NAS NIET GEVALIDEERD" },
            ["media_readonly"] = SubtitlesModule.Mountstand(alle),
            ["measured_at"] = Core.Outbox.Outbox.Iso(nu),
            ["next_cursor"] = volgende,
        };
    }

    private (IReadOnlyList<Spoor> Sporen, Beslissing Besluit) Inventariseer(Video video, Guid bib, IReadOnlyList<string> mappen, IReadOnlySet<Guid> kijkt, DateTimeOffset nu)
    {
        var sporen = module.MetSync(module.MetTekstTaal(Sporen(bronnen.GetMediaStreams(new MediaStreamQuery { ItemId = video.Id, Type = MediaStreamType.Subtitle }), mappen)));
        var ids = video.ProviderIds.SelectMany(p => new[] { p.Value, p.Key + ":" + p.Value }).ToList();
        var sinds = new DateTimeOffset(DateTime.SpecifyKind(video.DateCreated, DateTimeKind.Utc));
        var besluit = Beslisregels.Beslis(new BeslisInvoer(sporen, mediaGuard.Ondertitels, ids, sinds, kijkt.Contains(video.Id)), nu);
        module.Bewaar(video.Id, bib, besluit.Status, sporen, nu);
        return (sporen, besluit);
    }

    /// <summary>De items waar nu naar gekeken wordt (regel 6 van F3.3.7); alleen de item-ID's, niet wie kijkt.</summary>
    private HashSet<Guid> Kijkt() => sessies.Sessions.Select(s => s.NowPlayingItem?.Id).OfType<Guid>().ToHashSet();

    private static string BronNaam(MgOndertitels mg) => mg.Status != MgStatus.Ok ? "onbekend"
        : mg.Bron is null ? "geen"
        : mg.Bron.Equals("bazarr", StringComparison.OrdinalIgnoreCase) ? "bazarr"
        : mg.Bron.Equals("opensubtitles", StringComparison.OrdinalIgnoreCase) ? "opensubtitles" : "onbekend";

    private IEnumerable<Video> Videos(Guid bib)
    {
        for (var begin = 0; ; begin += Pagina)
        {
            var pagina = bibliotheek.GetItemList(new InternalItemsQuery
            {
                ParentId = bib,
                Recursive = true,
                MediaTypes = [MediaType.Video],
                StartIndex = begin,
                Limit = Pagina,
            });
            foreach (var item in pagina.OfType<Video>())
            {
                yield return item;
            }

            if (pagina.Count < Pagina)
            {
                yield break;
            }
        }
    }

    private string MgStand() => mediaGuard.Beeld.Status switch
    {
        MgStatus.Ok => "gekoppeld",
        MgStatus.Geweigerd => "sleutel_geweigerd",
        _ => mediaGuard.HeeftVervoer ? "onbekend" : "niet_gekoppeld",
    };

    /// <summary>Of een bestandsnaam de markering van een eigen kopie draagt (<c>.Gesynchroniseerd.</c> of <c>.Machinevertaling.</c>).</summary>
    internal static bool IsEigen(string naam) => _eigen.Any(e => naam.Contains(e.Markering, StringComparison.Ordinal));

    internal static string ExternSleutel(string? pad)
    {
        if (string.IsNullOrEmpty(pad))
        {
            return StreamKey.Extern(string.Empty, -1, DateTime.UnixEpoch);
        }

        try
        {
            return StreamKey.Extern(pad).Waarde;
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            // Onleesbaar of verdwenen: een vaste sleutel op het pad alleen; de volgende herscan geeft de echte.
            return StreamKey.Extern(pad, -1, DateTime.UnixEpoch);
        }
    }

    private static List<string> Vlaggen(MediaStream s)
    {
        var vlaggen = new List<string>();
        if (s.IsForced)
        {
            vlaggen.Add("forced");
        }

        if (s.IsHearingImpaired)
        {
            vlaggen.Add("sdh");
        }

        if (s.IsDefault)
        {
            vlaggen.Add("default");
        }

        // MediaStream kent geen commentaarvlag; de titel is de enige bron.
        if (s.Title is { } titel && (titel.Contains("commentary", StringComparison.OrdinalIgnoreCase) || titel.Contains("commentaar", StringComparison.OrdinalIgnoreCase)))
        {
            vlaggen.Add("commentary");
        }

        return vlaggen;
    }

    private static string Herkomst(MediaStream s, IReadOnlyList<string> bibliotheekMappen)
    {
        if (!s.IsExternal)
        {
            return "ingebed";
        }

        var naam = Path.GetFileName(s.Path ?? string.Empty);
        // Alleen buiten de mediamappen telt een markering als eigen kopie: een bestand in de bibliotheek is altijd extern_media.
        var inBibliotheek = bibliotheekMappen.Any(m => (s.Path ?? string.Empty).StartsWith(m.TrimEnd('/') + "/", StringComparison.Ordinal));
        var eigen = _eigen.FirstOrDefault(e => naam.Contains(e.Markering, StringComparison.Ordinal));
        return !inBibliotheek && eigen.Herkomst is not null ? eigen.Herkomst : "extern_media";
    }
}
