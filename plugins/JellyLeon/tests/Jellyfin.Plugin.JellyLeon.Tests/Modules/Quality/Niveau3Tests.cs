using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Modules.Quality;
using Jellyfin.Plugin.JellyLeon.Modules.Subtitles;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;

/// <summary>S-G3-13 (B03-054): de beslisregels van niveau 3 (teksttaal tegen tag, ondertitelsync) op metingen zoals de F3-toolkit ze levert.</summary>
public sealed class DetectieNiveau3Tests
{
    private static readonly KwaliteitSpoor[] _video = [new("video", "h264", "eng")];

    private static OndertitelFeit Tekst(string? tag, string? gemeten = null, double zekerheid = 0.97, int tekens = 900, bool forced = false, bool standaard = false)
        => new(new KwaliteitOndertitel("emb:0:subrip:" + tag, tag, forced, standaard, "text", null), gemeten is null ? null : new TekstTaal(gemeten, zekerheid, gemeten == "nl" ? 1 : 0, 30, tekens), null);

    private static OndertitelFeit Extern(int? offsetMs, double? factor = 1.0, string uitkomst = "gesynchroniseerd", string? reden = null, bool standaard = false) => new(
        new KwaliteitOndertitel("ext:x", "nld", false, standaard, "text", "/m/film.nl.srt"), new TekstTaal("nl", 0.98, 1, 30, 900),
        new SyncMeting(uitkomst, reden, 40, offsetMs, 100.0, null, factor, 0.4));

    private static IReadOnlyList<Bevinding> Maak(params OndertitelFeit[] feiten) => Detectie.Niveau3(_video, feiten);

    private static (string Type, string Ernst, string? Reden)[] Samenvatting(IEnumerable<Bevinding> b) => [.. b.Select(x => (x.Type, x.Ernst, x.Reden)).OrderBy(x => x.Type, StringComparer.Ordinal)];

    [Theory]
    [InlineData("eng", "nl", true)] // het ToS-corpus: een Nederlandse tekst met de tag eng
    [InlineData("nld", "nl", false)]
    [InlineData("dut", "nl", false)] // 639-2/B
    [InlineData("nl-BE", "nl", false)] // regio-suffix
    [InlineData("Dutch", "nl", false)]
    [InlineData("deu", "nl", true)]
    public void Teksttaal_TegenTag(string tag, string gemeten, bool mismatch)
    {
        var uit = Maak(Tekst(tag, gemeten));
        Assert.Equal(mismatch, uit.Any(b => b.Type == "subtitle_language_mismatch" && b.Ernst == "middel"));
    }

    [Theory]
    [InlineData(99, 0.99)] // te weinig tekst
    [InlineData(900, 0.89)] // te weinig zekerheid
    public void Teksttaal_ZonderGenoegBewijs_GeeftGeenUitspraak(int tekens, double zekerheid) =>
        Assert.DoesNotContain(Maak(Tekst("eng", "nl", zekerheid, tekens)), b => b.Type == "subtitle_language_mismatch");

    [Fact]
    public void Teksttaal_ExactOpDeGrenzen_IsEenMismatch() =>
        Assert.Contains(Maak(Tekst("eng", "nl", 0.9, 100)), b => b.Type == "subtitle_language_mismatch");

    [Fact]
    public void Teksttaal_GeforceerdOfOnbepaaldeTag_GeeftGeenUitspraak()
    {
        Assert.DoesNotContain(Maak(Tekst("eng", "nl", forced: true)), b => b.Type == "subtitle_language_mismatch");
        Assert.DoesNotContain(Maak(Tekst("und", "nl")), b => b.Type == "subtitle_language_mismatch");
        Assert.DoesNotContain(Maak(Tekst(null, "nl")), b => b.Type == "subtitle_language_mismatch");
    }

    [Fact]
    public void Mismatch_Metingen_BevattenGeenTekstOfPad()
    {
        var b = Assert.Single(Maak(Tekst("eng", "nl")), x => x.Type == "subtitle_language_mismatch");
        Assert.Equal(("taal", "3", null), (b.Categorie, b.Niveau, b.Reden));
        var spoor = b.Metingen["sporen"]!.AsArray().Single()!;
        Assert.Equal(("en", "nl"), ((string)spoor["tag"]!, (string)spoor["gemeten"]!));
        Assert.DoesNotContain("emb:", b.Metingen.ToJsonString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(-2490, "subtitle_offset", "middel", null)]
    [InlineData(500, "subtitle_offset", "middel", null)] // de grens zelf telt mee
    [InlineData(499, "subtitle_offset", "aanwijzing", "offset_klein")]
    [InlineData(300, "subtitle_offset", "aanwijzing", "offset_klein")]
    [InlineData(250, "subtitle_offset", "aanwijzing", "offset_klein")]
    [InlineData(35_000, "subtitle_wrong_version", "aanwijzing", "offset_boven_30s")]
    [InlineData(-89_600, "subtitle_wrong_version", "aanwijzing", "offset_boven_30s")]
    public void Sync_Offset_Ernst(int offsetMs, string type, string ernst, string? reden) =>
        Assert.Contains((type, ernst, reden), Samenvatting(Maak(Extern(offsetMs))));

    [Theory]
    [InlineData(249)]
    [InlineData(0)]
    [InlineData(-120)]
    public void Sync_KleineOffset_GeeftGeenBevinding(int offsetMs) => Assert.DoesNotContain(Maak(Extern(offsetMs)), b => b.Type != "not_checkable");

    [Theory]
    [InlineData(0.959, true)] // 25 -> 23,976 fps
    [InlineData(1.0427, true)]
    [InlineData(1.0049, false)]
    [InlineData(0.9951, false)]
    [InlineData(1.0, false)]
    public void Sync_Framerate(double factor, bool drift) =>
        Assert.Equal(drift, Maak(Extern(0, factor)).Any(b => b is { Type: "subtitle_framerate_drift", Ernst: "middel" }));

    [Fact]
    public void Sync_TeBeoordelen_WordtNooitHogerDanEenAanwijzing()
    {
        var uit = Maak(Extern(-2490, 0.959, "te_beoordelen", "vermoedelijke_knip"));
        Assert.All(uit, b => Assert.Equal("aanwijzing", b.Ernst));
        Assert.Contains(uit, b => b.Type == "subtitle_offset");
        Assert.Contains(uit, b => b.Type == "subtitle_framerate_drift");
    }

    [Fact]
    public void Sync_AndereVersie_IsEenAanwijzing() =>
        Assert.Equal([("subtitle_wrong_version", "aanwijzing", "andere_versie")], Samenvatting(Maak(Extern(null, null, "andere_versie", "verschuiving_te_groot"))));

    [Fact]
    public void Sync_GeenDialoog_IsAlleenInDeStandaardsporenEenAanwijzing()
    {
        Assert.Contains(("dialogue_missing_in_default_track", "aanwijzing", "geen_dialoog_bij_cues"), Samenvatting(Maak(Extern(null, null, "niet_te_synchroniseren", "geen_dialoog_bij_cues", true))));
        Assert.Equal([("not_checkable", "onbekend", "geen_dialoog_bij_cues")], Samenvatting(Maak(Extern(null, null, "niet_te_synchroniseren", "geen_dialoog_bij_cues"))));
    }

    [Fact]
    public void Sync_Geweigerd_OfNietGemeten_IsOnbekendMetReden()
    {
        Assert.Equal([("not_checkable", "onbekend", "te_weinig_cues")], Samenvatting(Maak(Extern(null, null, "geweigerd", "te_weinig_cues"))));
        var zonder = new OndertitelFeit(new KwaliteitOndertitel("ext:x", "nld", false, false, "text", "/m/film.nl.srt"), new TekstTaal("nl", 0.98, 1, 30, 900), null);
        Assert.Equal([("not_checkable", "onbekend", "sync_not_measured")], Samenvatting(Maak(zonder)));
    }

    [Fact]
    public void Audio_ZonderSpraakherkenning_IsOnbekendMetReden_EnGeenBevinding()
    {
        // Engelse audio met de tag nld: zonder STT geen uitspraak (alleen "onbekend: stt_disabled"), nooit een bevinding.
        var uit = Detectie.Niveau3([new("video", "h264", "eng"), new("audio", "ac3", "nld")], []);
        var b = Assert.Single(uit);
        Assert.Equal(("not_checkable", "onbekend", "stt_disabled", "taal", "3"), (b.Type, b.Ernst, b.Reden, b.Categorie, b.Niveau));
    }

    [Fact]
    public void Toolkit_Ontbreekt_IsOnbekendMetReden() =>
        Assert.Contains(("not_checkable", "onbekend", "toolkit_unavailable"), Samenvatting(Detectie.Niveau3(_video, [], true)));

    [Fact]
    public void Beeldondertitels_EnWebVtt_ZijnOnbekend()
    {
        var beeld = new OndertitelFeit(new KwaliteitOndertitel("emb:1:hdmv_pgs_subtitle:eng", "eng", false, false, "image", null), null, null);
        var vtt = new OndertitelFeit(new KwaliteitOndertitel("ext:v", "eng", false, false, "webvtt", "/m/film.en.vtt"), null, null);
        Assert.Equal([("not_checkable", "onbekend", "image_subtitle"), ("not_checkable", "onbekend", "webvtt_not_supported")], Samenvatting(Maak(beeld, vtt)).OrderBy(x => x.Reden, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void MeAlsHoofdspoor_IsHooguitEenAanwijzing()
    {
        // Het M&E-hoofdspoor (corpus): de default-audio heeft geen dialoog; de dialoogtoets op de sync geeft dan hooguit een aanwijzing.
        var uit = Detectie.Niveau3([new("video", "h264", "eng"), new("audio", "ac3", "eng"), new("audio", "ac3", "eng")], [Extern(null, null, "niet_te_synchroniseren", "geen_dialoog_bij_cues", true)]);
        Assert.All(uit, b => Assert.Contains(b.Ernst, new[] { "aanwijzing", "onbekend" }));
    }

    [Theory]
    [InlineData("NLD", "nl")]
    [InlineData("nl_NL", "nl")]
    [InlineData("fre", "fr")]
    [InlineData("vie", "vi")]
    [InlineData("ind", "id")]
    [InlineData("tha", "th")]
    [InlineData("est", "et")]
    [InlineData("slv", "sl")]
    [InlineData("isl", "is")]
    [InlineData("ice", "is")]
    [InlineData("fas", "fa")]
    [InlineData("per", "fa")]
    [InlineData("msa", "ms")]
    [InlineData("vi", "vi")]
    [InlineData("nob", "no")]
    [InlineData("nb", "no")]
    [InlineData("nno", "no")]
    [InlineData("nn", "no")]
    [InlineData("iw", "he")]
    [InlineData("in", "id")]
    [InlineData("ji", "yi")]
    [InlineData("zz", null)]
    [InlineData("zxx", null)]
    [InlineData("qqq", null)]
    [InlineData(null, null)]
    public void Taalcode_Normaliseert(string? invoer, string? verwacht) => Assert.Equal(verwacht, Detectie.Taalcode(invoer));

    [Fact]
    public void Vietnamees_MetDrieletterigeTag_IsGeenMismatch_EnEenOnherleidbareTagGeeftGeenUitspraak()
    {
        Assert.DoesNotContain(Maak(Tekst("vie", "vi")), b => b.Type == "subtitle_language_mismatch");
        Assert.DoesNotContain(Maak(Tekst("qqq", "nl")), b => b.Type == "subtitle_language_mismatch");
        Assert.Contains(Maak(Tekst("vie", "nl")), b => b.Type == "subtitle_language_mismatch");
        Assert.DoesNotContain(Maak(Tekst("nob", "no")), b => b.Type == "subtitle_language_mismatch");
        Assert.DoesNotContain(Maak(Tekst("nno", "nn")), b => b.Type == "subtitle_language_mismatch");
        Assert.DoesNotContain(Maak(Tekst("zz", "nl")), b => b.Type == "subtitle_language_mismatch");
    }

    [Fact]
    public void TekstspoorZonderMeting_IsOnbekend_NooitStilInOrde()
    {
        var geen = Tekst("eng");
        var leeg = new OndertitelFeit(geen.Spoor, new TekstTaal("nl", 1, 0, 0, 0), null);
        Assert.Equal([("not_checkable", "onbekend", "subtitle_not_measured")], Samenvatting(Maak(geen, leeg)));
    }
}

/// <summary>S-G3-13: de aanvraag en verwerking van de metingen van niveau 3 door <see cref="QualityDienst"/> met een nagebouwde bibliotheek en opgenomen werkeruitkomsten.</summary>
public sealed class Niveau3DienstTests : IDisposable
{
    private readonly Harnas _h;
    private readonly KwaliteitControleTests.NepBron _bron = new();
    private readonly string _map;
    private readonly Guid _bib = Guid.NewGuid();

    public Niveau3DienstTests()
    {
        _h = new Harnas(extraDiensten: d => d.AddSingleton<IKwaliteitBron>(_bron));
        _map = Directory.CreateDirectory(Path.Combine(_h.Map, "media", "films")).FullName;
        _h.Media.Mappen.Add(_map);
        _bron.Mappen.Add(_map);
        _h.Schakelaars.Zet(QualityModule.ModuleSlug, true);
        _h.Dienst<QualityModule>().Mount = _ => MountCheck.Uitkomst.AlleenLezen;
        _h.Dienst<CoreDatabase>().Db.Met(v => JlDatabase.Getal(v, "SELECT 1"));
        Dienst.StartAsync(CancellationToken.None).GetAwaiter().GetResult(); // zoals de host: de dienst volgt de uitkomsten van de planner
        Dienst.Poort = _ => true; // de planner zelf (nacht, geen kijksessie, alleen-lezen mount) is niet het onderwerp van deze tests
    }

    public void Dispose() => _h.Dispose();

    private QualityDienst Dienst => _h.Dienst<QualityDienst>();

    private BatchWachtrij Rij => _h.Dienst<BatchWachtrij>();

    private (KwaliteitItem Item, string Ondertitel) Maak(bool ingebed, bool uitwendig)
    {
        var pad = Path.Combine(_map, "film.mkv");
        File.WriteAllBytes(pad, [1, 2, 3, 4]);
        var ondertitel = Path.Combine(_map, "film.nl.srt");
        File.WriteAllText(ondertitel, "1\n00:00:01,000 --> 00:00:02,000\nHallo\n");
        var ondertitels = new List<KwaliteitOndertitel>();
        if (ingebed)
        {
            ondertitels.Add(new KwaliteitOndertitel("emb:0:subrip:eng:0:000000000000", "eng", false, true, "text", null));
        }

        if (uitwendig)
        {
            ondertitels.Add(new KwaliteitOndertitel(OndertitelInventaris.ExternSleutel(ondertitel), "nld", false, false, "text", ondertitel));
        }

        var item = new KwaliteitItem(Guid.NewGuid(), _bib, pad, [new("video", "h264", "eng"), new("audio", "ac3", "nld")], ondertitels);
        _bron.Items.Add(item);
        return (item, ondertitel);
    }

    private List<BatchTaak> Neem()
    {
        var lijst = new List<BatchTaak>();
        while (Rij.ProbeerNeem(out var taak))
        {
            lijst.Add(taak!);
        }

        return lijst;
    }

    private async Task<List<(string Type, string Ernst, string? Reden)>> Bevindingen(KwaliteitItem item)
    {
        var antwoord = await _h.Roep("quality.item", pad: new() { ["itemId"] = item.Id.ToString("N") });
        Assert.True(antwoord.Status == 200, antwoord.Json?.ToJsonString());
        return [.. antwoord.Json!["findings"]!.AsArray().Select(b => ((string)b!["type"]!, (string)b["severity"]!, (string?)b["reason_code"]))];
    }

    private static JsonObject Taal(string taal, int tekens) => new() { ["taal"] = taal, ["zekerheid"] = 0.98, ["nl_aandeel"] = taal == "nl" ? 1.0 : 0.0, ["cues"] = 30, ["tekens"] = tekens };

    private static JsonObject Sync(int offsetMs, double factor) => new()
    {
        ["uitkomst"] = "gesynchroniseerd", ["reden"] = null, ["rest_ms"] = 40, ["offset_ms"] = offsetMs, ["score"] = 9000.0, ["factor"] = factor, ["contrast"] = 0.4,
        ["kopie"] = new JsonObject { ["sleutel"] = "x", ["sha256"] = new string('a', 64), ["bytes"] = 10 },
    };

    [Fact]
    public async Task VraagtDeToolkit_WachtOpDeMetingen_EnBewaartDanDeBevindingen()
    {
        _h.Schakelaars.Zet(SubtitlesModule.ModuleSlug, true);
        var (item, ondertitel) = Maak(true, true);
        var nu = _h.Klok.Nu;

        Assert.False(Dienst.Niveau3Stap(item, nu)); // eerst de bestandspas voor de ingebedde tekst en de metingen van het externe bestand
        var taken = Neem();
        Assert.Equal(
            [QualityModule.ScanJob, SubtitlesModule.InventarisJob, SubtitlesModule.SyncJob],
            taken.Select(t => t.JobType).OrderBy(t => t == QualityModule.ScanJob ? 0 : t == SubtitlesModule.InventarisJob ? 1 : 2));
        foreach (var t in taken.Where(t => t.JobType != SubtitlesModule.InventarisJob || t.Bron != item.Pad))
        {
            if (t.JobType == SubtitlesModule.InventarisJob)
            {
                _h.Dienst<SubtitlesModule>().NeemOp(t, Taal("nl", 800), nu);
            }
            else if (t.JobType == SubtitlesModule.SyncJob)
            {
                _h.Dienst<SubtitlesModule>().NeemOp(t, Sync(-2490, 0.959), nu);
            }

            Rij.MeldAfgerond(t, new JsonObject(), null);
        }

        Assert.False(Dienst.Niveau3Stap(item, nu)); // de pas is klaar: nu de taal van de ingebedde tekst op de video
        var inventaris = Assert.Single(Neem());
        Assert.Equal((SubtitlesModule.InventarisJob, item.Pad), (inventaris.JobType, inventaris.Bron));
        var verzoek = _h.Dienst<SubtitlesModule>().Verzoek(inventaris)!;
        Assert.Equal(("subtitle.inventory", true), ((string)verzoek["taak"]!, (bool)verzoek["ingebed"]!));
        _h.Dienst<SubtitlesModule>().NeemOp(inventaris, new JsonObject { ["sporen"] = new JsonArray(new JsonObject { ["spoorsleutel"] = item.Ondertitels![0].Sleutel, ["tag"] = "eng", ["taal"] = "nl", ["zekerheid"] = 0.98, ["nl_aandeel"] = 1.0, ["cues"] = 26, ["tekens"] = 700 }) }, nu);
        Rij.MeldAfgerond(inventaris, new JsonObject(), null);

        Assert.True(Dienst.Niveau3Stap(item, nu));
        var uit = await Bevindingen(item);
        Assert.Contains(("subtitle_language_mismatch", "middel", null), uit);
        Assert.Contains(("subtitle_offset", "middel", null), uit);
        Assert.Contains(("subtitle_framerate_drift", "middel", null), uit);
        Assert.Contains(("not_checkable", "onbekend", "stt_disabled"), uit);
        Assert.True(_h.Dienst<QualityModule>().Dekking(item.Id)["level3"]!.GetValue<bool>());
        Assert.False(File.Exists(ondertitel + ".kopie")); // niets geschreven naast het medium
    }

    [Fact]
    public void GeslotenPlannerPoort_VraagtNietsAan_EnLaatHetItemWachten()
    {
        _h.Schakelaars.Zet(SubtitlesModule.ModuleSlug, true);
        var (item, _) = Maak(true, true);
        Dienst.Poort = jobType => jobType != QualityModule.ContrastJob;
        Assert.False(Dienst.Niveau3Stap(item, _h.Klok.Nu));
        Assert.Empty(Neem());
        Assert.False(_h.Dienst<QualityModule>().Dekking(item.Id)["level3"]!.GetValue<bool>());
    }

    [Fact]
    public async Task ToolkitUit_GeeftToolkitUnavailable_ZonderCrash()
    {
        var (item, _) = Maak(true, true); // de module subtitles staat uit
        Assert.True(Dienst.Niveau3Stap(item, _h.Klok.Nu));
        var uit = await Bevindingen(item);
        Assert.Contains(("not_checkable", "onbekend", "toolkit_unavailable"), uit);
        Assert.DoesNotContain(uit, b => b.Item1 != "not_checkable");
        Assert.Empty(Neem());
        Assert.False(_h.Dienst<QualityModule>().Dekking(item.Id)["level3"]!.GetValue<bool>()); // na het aanzetten van de module opnieuw aanvragen
        Assert.False(_h.Dienst<QualityModule>().Gecontroleerd(item.Pad, 4, 0, "3"));
    }

    [Fact]
    public async Task WerkerMeldtDependencyUnavailable_IsToolkitUnavailable_ZonderAndereBevindingen()
    {
        _h.Schakelaars.Zet(SubtitlesModule.ModuleSlug, true);
        var (item, _) = Maak(false, true);
        Assert.False(Dienst.Niveau3Stap(item, _h.Klok.Nu));
        foreach (var t in Neem())
        {
            Rij.MeldAfgerond(t, null, "dependency_unavailable");
        }

        Assert.True(Dienst.Niveau3Stap(item, _h.Klok.Nu));
        var uit = await Bevindingen(item);
        Assert.Contains(("not_checkable", "onbekend", "toolkit_unavailable"), uit);
        Assert.DoesNotContain(uit, b => b.Item1 is "subtitle_offset" or "subtitle_language_mismatch");
        Assert.False(_h.Dienst<QualityModule>().Dekking(item.Id)["level3"]!.GetValue<bool>());
    }

    [Fact]
    public async Task ItemBuitenDeEersteTweehonderd_KrijgtNietDirectWorkerFailed()
    {
        _h.Schakelaars.Zet(SubtitlesModule.ModuleSlug, true);
        var items = Enumerable.Range(0, QualityDienst.BatchPerTik + 50).Select(i => new KwaliteitItem(Guid.NewGuid(), _bib, Path.Combine(_map, $"f{i}.mkv"), [new("video", "h264", "eng")], [])).ToList();
        foreach (var i in items)
        {
            _bron.Items.Add(i);
            File.WriteAllBytes(i.Pad, [1]);
            Dienst.Aanvragen3(i.Id);
        }

        _h.Klok.Nu += QualityDienst.Niveau3Wacht + TimeSpan.FromHours(1); // lang in de rij gestaan, nog nooit aan de beurt geweest
        Dienst.Verwerk();
        Dienst.Verwerk();
        var laatste = items[^1];
        Assert.DoesNotContain(("not_checkable", "onbekend", "worker_failed"), await Bevindingen(laatste));
    }

    [Fact]
    public async Task TekstspoorZonderTaalmeting_IsOnbekendSubtitleNotMeasured()
    {
        _h.Schakelaars.Zet(SubtitlesModule.ModuleSlug, true);
        var (item, _) = Maak(false, true);
        Assert.False(Dienst.Niveau3Stap(item, _h.Klok.Nu));
        foreach (var t in Neem())
        {
            // een geweigerde of lege inventaris: er komt geen tekst_taal, maar de sync wel
            if (t.JobType == SubtitlesModule.SyncJob)
            {
                _h.Dienst<SubtitlesModule>().NeemOp(t, Sync(30, 1.0), _h.Klok.Nu);
            }

            Rij.MeldAfgerond(t, new JsonObject(), null);
        }

        Assert.True(Dienst.Niveau3Stap(item, _h.Klok.Nu));
        Assert.Contains(("not_checkable", "onbekend", "subtitle_not_measured"), await Bevindingen(item));
    }

    [Fact]
    public async Task KortExternSpoor_GeeftGeenTaaluitspraak()
    {
        _h.Schakelaars.Zet(SubtitlesModule.ModuleSlug, true);
        var (item, ondertitel) = Maak(false, true);
        Assert.False(Dienst.Niveau3Stap(item, _h.Klok.Nu));
        foreach (var t in Neem())
        {
            _h.Dienst<SubtitlesModule>().NeemOp(t, t.JobType == SubtitlesModule.SyncJob ? Sync(30, 1.0) : Taal("en", 60), _h.Klok.Nu);
            Rij.MeldAfgerond(t, new JsonObject(), null);
        }

        Assert.True(Dienst.Niveau3Stap(item, _h.Klok.Nu));
        var uit = await Bevindingen(item);
        Assert.DoesNotContain(uit, b => b.Item1 is "subtitle_language_mismatch" or "subtitle_offset");
    }

    [Fact]
    public async Task Niveau3_LaatDeBevindingenVanNiveau1Staan()
    {
        var (item, _) = Maak(false, false);
        var pad = item.Pad;
        _h.Dienst<QualityModule>().BewaarUitkomst(item.Id, _bib, pad, 4, 0, null, "1", [new Bevinding("truncated", "video", "hoog", "1", "demuxer", null, [], [])], _h.Klok.Nu);
        _h.Schakelaars.Zet(SubtitlesModule.ModuleSlug, true);
        Assert.True(Dienst.Niveau3Stap(item, _h.Klok.Nu));
        Assert.Contains(("truncated", "hoog", null), await Bevindingen(item));
        Assert.False(_h.Dienst<QualityModule>().Gecontroleerd(pad, 4, 0, "1.5")); // niveau 3 telt niet als steekproef
    }
}
