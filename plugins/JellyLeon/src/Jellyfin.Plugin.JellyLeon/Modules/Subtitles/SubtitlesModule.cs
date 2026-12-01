using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>
/// Module Subtitles (F3, subfase 3A, B03-040): alleen lezen. Bewaart in subtitles.db per item de inventaris van de
/// ondertitelsporen met hun stabiele <c>track_key</c> (plan §10.12) en de NL-status. Schrijft niets anders: geen
/// mediabestand, geen bibliotheek, geen kijkgeschiedenis (F3.4.2; de analyzer JL0001 en JL0002 kent voor deze namespace
/// geen uitzondering).
/// </summary>
internal sealed class SubtitlesModule : ModuleBasis
{
    public const string ModuleSlug = "subtitles";
    private const string Schema = """
        CREATE TABLE items(item TEXT PRIMARY KEY, bibliotheek TEXT NOT NULL, status TEXT NOT NULL, gemeten INTEGER NOT NULL);
        CREATE INDEX items_bibliotheek ON items(bibliotheek);
        CREATE TABLE sporen(item TEXT NOT NULL, track_key TEXT NOT NULL, soort TEXT NOT NULL, taal TEXT NOT NULL,
            vlaggen TEXT NOT NULL, herkomst TEXT NOT NULL, PRIMARY KEY(item, track_key));
        """;

    public SubtitlesModule(JlPaths paden, SecretStore geheimen)
        : base(paden, ModuleSlug, 90, [Schema], geheimen, [])
    {
    }

    public override string Naam => "Ondertitels";

    public override IReadOnlyList<string> ItemTypes => [];

    public override IReadOnlyList<string> EventTypes => [];

    public override IReadOnlyList<string> JobTypes => [];

    // Het register noemt elke module; deze tabellen bevatten geen account en geen sessie.
    public override IReadOnlyList<PersoonsgegevenRegel> Persoonsgegevens { get; } =
    [
        new(ModuleSlug, "items en sporen", "geen: alleen item-ID's, ondertitelsporen en NL-status", "NL-dekking per item tonen",
            "tot het item bij een volledige inventaris niet meer gezien wordt", "niets te wissen: geen account"),
    ];

    public override IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu) => [];

    public override int VerwijderGebruiker(Guid gebruiker) => 0;

    public override int TelGebruiker(Guid gebruiker) => 0;

    public override JsonObject Status(DateTimeOffset nu) => Db.Met(v => new JsonObject
    {
        ["module"] = ModuleSlug,
        ["observed_at"] = Core.Outbox.Outbox.Iso(nu),
        ["items"] = JlDatabase.Getal(v, "SELECT COUNT(*) FROM items"),
        ["sporen"] = JlDatabase.Getal(v, "SELECT COUNT(*) FROM sporen"),
    });

    /// <summary>Vervangt de inventaris van één item in één transactie.</summary>
    public void Bewaar(Guid item, Guid bibliotheek, string status, IReadOnlyList<Spoor> sporen, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        var id = item.ToString("N");
        JlDatabase.Voer(v, "DELETE FROM sporen WHERE item = $i", ("$i", id));
        JlDatabase.Voer(v, "INSERT INTO items(item, bibliotheek, status, gemeten) VALUES($i, $b, $s, $t) "
            + "ON CONFLICT(item) DO UPDATE SET bibliotheek = $b, status = $s, gemeten = $t",
            ("$i", id), ("$b", bibliotheek.ToString("N")), ("$s", status), ("$t", nu.ToUnixTimeSeconds()));
        foreach (var spoor in sporen.DistinctBy(s => s.TrackKey, StringComparer.Ordinal))
        {
            JlDatabase.Voer(v, "INSERT INTO sporen(item, track_key, soort, taal, vlaggen, herkomst) VALUES($i, $k, $s, $t, $v, $h)",
                ("$i", id), ("$k", spoor.TrackKey), ("$s", spoor.Soort), ("$t", spoor.Taal), ("$v", string.Join(',', spoor.Vlaggen)), ("$h", spoor.Herkomst));
        }
    });

    /// <summary>Haalt items weg die bij een volledige ronde van een bibliotheek niet meer gezien zijn.</summary>
    public int RuimOp(Guid bibliotheek, DateTimeOffset begin) => Db.Transactioneel(v =>
    {
        var b = bibliotheek.ToString("N");
        var t = begin.ToUnixTimeSeconds();
        JlDatabase.Voer(v, "DELETE FROM sporen WHERE item IN (SELECT item FROM items WHERE bibliotheek = $b AND gemeten < $t)", ("$b", b), ("$t", t));
        return JlDatabase.Voer(v, "DELETE FROM items WHERE bibliotheek = $b AND gemeten < $t", ("$b", b), ("$t", t));
    });

    /// <summary>De bewaarde track_keys van een item (voor tests en latere stappen).</summary>
    public IReadOnlyList<string> TrackKeys(Guid item) => Db.Met(v => JlDatabase.Rijen(
        v, "SELECT track_key FROM sporen WHERE item = $i ORDER BY track_key", ("$i", item.ToString("N")))
        .Select(r => (string)r[0]!).ToList());

    /// <summary>De mountstand van alle bibliotheeklocaties, zonder schrijfpoging (F3.4.2).</summary>
    public static string Mountstand(IReadOnlyList<string> paden)
    {
        var uitkomsten = paden.Select(MountCheck.BeoordeelBibliotheek).ToArray();
        return uitkomsten.Contains(MountCheck.Uitkomst.Schrijfbaar) ? "schrijfbaar"
            : uitkomsten.Length > 0 && uitkomsten.All(u => u == MountCheck.Uitkomst.AlleenLezen) ? "alleen_lezen" : "onbekend";
    }
}

/// <summary>
/// Health-checks <c>subtitles.media_readonly</c> (F3.5.6: <c>down</c> zodra een bibliotheekmount schrijfbaar is, onbekend is nooit
/// groen) en <c>subtitles.mediaguard</c> (S-G3-07). Alleen zolang de module aan staat.
/// </summary>
internal sealed class SubtitlesHealthBron(IModuleSwitches schakelaars, IMediaMappen media, MediaGuardClient mediaGuard) : IHealthBron
{
    public IEnumerable<JsonObject> Checks(DateTimeOffset nu)
    {
        if (!schakelaars.IsAan(SubtitlesModule.ModuleSlug))
        {
            yield break;
        }

        var stand = SubtitlesModule.Mountstand(media.Paden());
        var status = stand switch { "alleen_lezen" => "healthy", "schrijfbaar" => "down", _ => "unknown" };
        yield return ConnectorService.Check("subtitles.media_readonly", status, nu, new JsonObject { ["reason"] = stand });

        // F3.5.6: "unknown" bij een geweigerde sleutel of een onbereikbare MediaGuard; de Hub maakt daar het incident van. Zonder weg
        // naar MediaGuard is er niets stuk (dan wacht de regel op de bibliotheektijd) en blijft de check healthy.
        var mg = mediaGuard.Ondertitels;
        var gemeten = mediaGuard.HeeftVervoer;
#pragma warning disable CA1308 // De koppelwoorden zijn kleine letters in het contract.
        var detail = new JsonObject { ["koppeling"] = gemeten ? mg.Status.ToString().ToLowerInvariant() : "niet_gekoppeld", ["reden"] = gemeten ? mg.Reden : "geen_route_via_hub" };
#pragma warning restore CA1308
        yield return ConnectorService.Check("subtitles.mediaguard", !gemeten || mg.Status == MgStatus.Ok ? "healthy" : "unknown", gemeten ? mg.GemetenOp ?? nu : nu, detail);
    }
}

/// <summary>Eén ondertitelspoor uit de inventaris. <see cref="StreamIndex"/> is alleen voor weergave.</summary>
internal sealed record Spoor(string TrackKey, int StreamIndex, string Soort, string Taal, IReadOnlyList<string> Vlaggen, string Herkomst)
{
    public JsonObject Json() => new()
    {
        ["track_key"] = TrackKey,
        ["stream_index"] = StreamIndex,
        ["kind"] = Soort,
        ["language"] = Taal,
        ["language_detected"] = null,
        ["language_confidence"] = null,
        ["origin"] = Herkomst,
        ["flags"] = new JsonArray(Vlaggen.Select(v => (JsonNode)v).ToArray()),
        ["source_score"] = null,
        ["sync_residual_ms"] = null,
        ["sync_verdict"] = "niet_gemeten",
    };

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{TrackKey}@{StreamIndex}");
}
