using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Modules.Quality;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>
/// Module Subtitles (F3, subfase 3A, B03-040): alleen lezen. Bewaart in subtitles.db per item de inventaris van de
/// ondertitelsporen met hun stabiele <c>track_key</c> (plan §10.12) en de NL-status. Schrijft niets anders: geen
/// mediabestand, geen bibliotheek, geen kijkgeschiedenis (F3.4.2; de analyzer JL0001 en JL0002 kent voor deze namespace
/// geen uitzondering).
/// </summary>
internal sealed class SubtitlesModule : ModuleBasis, ITaakKosten, IBatchBron, IBatchUitkomst
{
    public const string ModuleSlug = "subtitles";

    /// <summary>De werkertaak die de taal uit de tekst van een extern ondertitelbestand meet (B03-041).</summary>
    public const string InventarisJob = "subtitle.inventory";

    private const long MiB = 1024 * 1024;
    private static readonly string[] _tekstBestanden = [".srt", ".ass", ".ssa"];
    private const string Schema = """
        CREATE TABLE items(item TEXT PRIMARY KEY, bibliotheek TEXT NOT NULL, status TEXT NOT NULL, gemeten INTEGER NOT NULL);
        CREATE INDEX items_bibliotheek ON items(bibliotheek);
        CREATE TABLE sporen(item TEXT NOT NULL, track_key TEXT NOT NULL, soort TEXT NOT NULL, taal TEXT NOT NULL,
            vlaggen TEXT NOT NULL, herkomst TEXT NOT NULL, PRIMARY KEY(item, track_key));
        """;

    // B03-041: de taal uit de tekst per extern spoor (de track_key bevat pad, grootte en mtime), en het signaal voor F4 per spoor.
    private const string TekstTaalSchema = """
        CREATE TABLE tekst_taal(track_key TEXT PRIMARY KEY, taal TEXT NOT NULL, zekerheid REAL NOT NULL, nl_aandeel REAL NOT NULL,
            cues INTEGER NOT NULL, gemeten INTEGER NOT NULL);
        ALTER TABLE sporen ADD COLUMN signaal TEXT NOT NULL DEFAULT '';
        """;

    public SubtitlesModule(JlPaths paden, SecretStore geheimen)
        : base(paden, ModuleSlug, 90, [Schema, TekstTaalSchema], geheimen, [])
    {
    }

    public override string Naam => "Ondertitels";

    public override IReadOnlyList<string> ItemTypes => [];

    public override IReadOnlyList<string> EventTypes => [];

    public override IReadOnlyList<string> JobTypes => [InventarisJob];

    /// <summary>Gets de kostenschatting van <see cref="InventarisJob"/>: leest een tekstbestand, geen decode; het taalmodel is het geheugen.</summary>
    public IReadOnlyList<TaakKosten> Kosten { get; } = [new(InventarisJob, 1, 1, [new("tekst", 128 * MiB, 0)])];

    // Het register noemt elke module; deze tabellen bevatten geen account en geen sessie.
    public override IReadOnlyList<PersoonsgegevenRegel> Persoonsgegevens { get; } =
    [
        new(ModuleSlug, "items en sporen", "geen: alleen item-ID's, ondertitelsporen, NL-status en de taal uit de tekst", "NL-dekking per item tonen",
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
            JlDatabase.Voer(v, "INSERT INTO sporen(item, track_key, soort, taal, vlaggen, herkomst, signaal) VALUES($i, $k, $s, $t, $v, $h, $g)",
                ("$i", id), ("$k", spoor.TrackKey), ("$s", spoor.Soort), ("$t", spoor.Taal), ("$v", string.Join(',', spoor.Vlaggen)), ("$h", spoor.Herkomst),
                ("$g", spoor.Signaal));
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

    /// <summary>
    /// De tekstbestanden naast de media (srt, ass, ssa; WebVTT valt in v1 buiten de ondersteuning, E-002) die nog geen taalmeting hebben; één <c>subtitle.inventory</c> per bestand.
    /// De track_key bevat grootte en mtime, dus een gewijzigd bestand komt vanzelf opnieuw aan de beurt.
    /// </summary>
    public IEnumerable<BatchVraag> BatchTaken(IReadOnlyList<string> mediamappen) =>
        mediamappen.SelectMany(map => QualityModule.Bestanden(map, 0))
            .Where(pad => _tekstBestanden.Contains(Path.GetExtension(pad), StringComparer.OrdinalIgnoreCase) && !Gemeten(OndertitelInventaris.ExternSleutel(pad)))
            .Take(BatchWachtrij.Max)
            .Select(pad => new BatchVraag(InventarisJob, 1, pad));

    /// <summary>Neemt het antwoord van <c>subtitle.inventory</c> over: alleen taal, zekerheid en aandelen, nooit tekst. Een ongeldig antwoord valt weg.</summary>
    public void NeemOp(BatchTaak taak, System.Text.Json.Nodes.JsonObject klaar, DateTimeOffset nu)
    {
        if (taak.JobType != InventarisJob || TekstTaal.Uit(klaar) is not { } meting)
        {
            return;
        }

        var sleutel = OndertitelInventaris.ExternSleutel(taak.Bron);
        Db.Transactioneel(v =>
        {
            JlDatabase.Voer(v, "DELETE FROM tekst_taal WHERE gemeten < $g", ("$g", nu.AddDays(-StandaardBewaarDagen).ToUnixTimeSeconds()));
            JlDatabase.Voer(v, "INSERT INTO tekst_taal(track_key, taal, zekerheid, nl_aandeel, cues, gemeten) VALUES($k, $t, $z, $n, $c, $m) "
                + "ON CONFLICT(track_key) DO UPDATE SET taal = $t, zekerheid = $z, nl_aandeel = $n, cues = $c, gemeten = $m",
                ("$k", sleutel), ("$t", meting.Taal), ("$z", meting.Zekerheid), ("$n", meting.NlAandeel), ("$c", meting.Cues), ("$m", nu.ToUnixTimeSeconds()));
        });
    }

    /// <summary>Voegt de bewaarde taal uit de tekst toe aan de sporen (alleen externe sporen hebben er een).</summary>
    public IReadOnlyList<Spoor> MetTekstTaal(IReadOnlyList<Spoor> sporen) => sporen.Count == 0 ? sporen : Db.Met(v => sporen.Select(s =>
        JlDatabase.Rijen(v, "SELECT taal, zekerheid, nl_aandeel FROM tekst_taal WHERE track_key = $k", ("$k", s.TrackKey)).FirstOrDefault() is { } r
            ? s with { TaalUitTekst = new TekstTaal((string)r[0]!, (double)r[1]!, (double)r[2]!) }
            : s).ToList());

    private bool Gemeten(string sleutel) => Db.Met(v => JlDatabase.Getal(v, "SELECT EXISTS(SELECT 1 FROM tekst_taal WHERE track_key = $k)", ("$k", sleutel))) != 0;

    /// <summary>Het bewaarde signaal per track_key van een item (voor F4 en tests); alleen sporen waar tag en tekst elkaar tegenspreken.</summary>
    public IReadOnlyDictionary<string, string> Signalen(Guid item) => Db.Met(v => JlDatabase.Rijen(
        v, "SELECT track_key, signaal FROM sporen WHERE item = $i AND signaal <> '' ORDER BY track_key", ("$i", item.ToString("N")))
        .ToDictionary(r => (string)r[0]!, r => (string)r[1]!, StringComparer.Ordinal));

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
internal sealed record Spoor(string TrackKey, int StreamIndex, string Soort, string Taal, IReadOnlyList<string> Vlaggen, string Herkomst, TekstTaal? TaalUitTekst = null)
{
    /// <summary>
    /// Gets het signaal voor F4 als de taaltag en de taal uit de tekst elkaar tegenspreken over Nederlands: <c>tekst_nl_tag_anders</c>
    /// (verkeerd getagde NL-tekst) of <c>tag_nl_tekst_anders</c>; anders leeg.
    /// </summary>
    public string Signaal => TaalUitTekst is null ? string.Empty
        : TaalUitTekst.IsNl && !OndertitelInventaris.IsNl(Taal) ? "tekst_nl_tag_anders"
        : !TaalUitTekst.IsNl && OndertitelInventaris.IsNl(Taal) ? "tag_nl_tekst_anders" : string.Empty;

    public JsonObject Json() => new()
    {
        ["track_key"] = TrackKey,
        ["stream_index"] = StreamIndex,
        ["kind"] = Soort,
        ["language"] = Taal,
        ["language_detected"] = TaalUitTekst?.Taal,
        ["language_confidence"] = TaalUitTekst?.Zekerheid,
        ["origin"] = Herkomst,
        ["flags"] = new JsonArray(Vlaggen.Select(v => (JsonNode)v).ToArray()),
        ["source_score"] = null,
        ["sync_residual_ms"] = null,
        ["sync_verdict"] = "niet_gemeten",
    };

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{TrackKey}@{StreamIndex}");
}

/// <summary>De taal uit de tekst van een ondertitelspoor (werkertaak <c>subtitle.inventory</c>): hoofdtaal, zekerheid en het aandeel Nederlandse cues.</summary>
internal sealed record TekstTaal(string Taal, double Zekerheid, double NlAandeel, int Cues = 0)
{
    /// <summary>De NL-drempel van B03-041: minstens 90 % van de cues ligt in Nederlandse vensters.</summary>
    public const double NlDrempel = 0.9;

    public bool IsNl => NlAandeel >= NlDrempel;

    /// <summary>Leest het antwoord van de werker; null bij een ontbrekend of ongeldig veld (vaste taalcode, kansen tussen 0 en 1).</summary>
    public static TekstTaal? Uit(System.Text.Json.Nodes.JsonObject klaar)
    {
        try
        {
            var taal = klaar["taal"]?.GetValue<string>();
            var zekerheid = klaar["zekerheid"]?.GetValue<double>();
            var nl = klaar["nl_aandeel"]?.GetValue<double>();
            var cues = klaar["cues"]?.GetValue<int>();
            return taal is { Length: >= 2 and <= 8 } && taal.All(c => char.IsAsciiLetterLower(c) || c == '-') && zekerheid is >= 0 and <= 1 && nl is >= 0 and <= 1
                && cues is > 0 ? new TekstTaal(taal, zekerheid.Value, nl.Value, cues.Value) : null;
        }
        catch (Exception fout) when (fout is InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
