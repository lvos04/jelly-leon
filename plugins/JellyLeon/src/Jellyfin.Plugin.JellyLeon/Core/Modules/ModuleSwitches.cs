using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Storage;

namespace Jellyfin.Plugin.JellyLeon.Core.Modules;

/// <summary>De schakelaars per module. Standaard staat elke module uit.</summary>
internal interface IModuleSwitches
{
    /// <summary>Gets de ETag van de huidige stand van alle schakelaars.</summary>
    string Etag { get; }

    bool HeeftGasten { get; }

    int GroepBewaarUren { get; }

    /// <summary>Gets a value indicating whether de webplugin gemeten syncwaarden mag zaaien (WatchTogether.SyncSeed.Enabled).</summary>
    bool SyncSeedAan => true;

    /// <summary>Gets het haperbeleid en de wachttijd voor een nieuwe groep (WatchTogether.LaggardPolicy en LaggardGraceSeconds, B03-025).</summary>
    (string Beleid, int Wachttijd) Haperbeleid => ("wachten", 10);

    /// <summary>Gets de toelatingsinstellingen van Watch Together (B03-025): Admission, MaxParticipants en GroupPauseLaneHoldMinutes.</summary>
    (string Admission, int MaxParticipants, int LaneHoldMinuten) Toelating => ("waarschuwen", 8, 30);

    /// <summary>De beheerinstellingen van Watch Together (S-G4-44), zoals de beheerpagina ze toont; onleesbaar geeft de veilige standaard.</summary>
    WatchInstellingen LeesWatch();

    /// <summary>Slaat de beheerinstellingen van Watch Together op. Raakt alleen de eigen configuratie, nooit een UserPolicy.</summary>
    void ZetWatch(WatchInstellingen nieuw);

    void VerwijderGast(Guid gebruiker);

    /// <summary>De ingestelde verzorgers van een kind (B03-023); leeg of onleesbaar = alleen volwassen beheerders (fail-closed).</summary>
    System.Collections.Generic.IReadOnlyList<Guid> Verzorgers(Guid kind) => [];

    /// <summary>Haalt een verwijderd account uit KidGuardians, als kind en als verzorger.</summary>
    void VerwijderVerzorger(Guid gebruiker)
    {
    }

    /// <summary>Waar als de beheerder dit account als gast aanwees; zonder leesbare configuratie geldt elk account als gast (fail-closed).</summary>
    bool IsGast(Guid gebruiker);

    void VerwijderSegmentEditor(Guid gebruiker);

    bool IsAan(string slug);

    bool IsSegmentEditor(Guid gebruiker) => false;

    /// <summary>Gets de meldingslimiet per gebruiker per 24 uur en de bewaartermijn in dagen na afhandeling (F6.4.5).</summary>
    (int PerDag, int BewaarDagen) Meldingen => (20, 30);

    /// <summary>Gets AutoPropagateConfirmed (<c>propose</c>, <c>apply_high_confidence</c> of <c>off</c>) en LearningEnabled (F6.3.7).</summary>
    (string Doorgeven, bool Leren) SegmentLeren => ("propose", true);

    /// <summary>Gets OutroEofGuardSeconds (0 tot 5, standaard 1,0; F6.7).</summary>
    double OutroEofGuard => Jellyfin.Plugin.JellyLeon.Modules.Segments.Beeld.Aftiteling.OutroEofGuardSeconds;

    void Zet(string slug, bool aan);

    /// <summary>Slaat OutroEofGuardSeconds op (0 tot 5; F6.7). Standaard een no-op zonder configuratie.</summary>
    void ZetOutroEofGuard(double seconden) { }

    /// <summary>Bewaart de vertaalinstellingen (S-P5-105); de aanroeper heeft ze al gecontroleerd.</summary>
    void ZetVertaling(Jellyfin.Plugin.JellyLeon.Configuration.TranslationOptions nieuw) { }

    /// <summary>Gets het ene vensterbeleid van de planner (S-G1-36); null geeft het standaardvenster.</summary>
    PlannerOptions? Planner => null;

    /// <summary>Gets het webadres waarmee een deeplink naar MediaGuard begint (MediaGuard.DeeplinkBasis); alleen voor een link, nooit voor een aanroep.</summary>
    string? MediaGuardDeeplink => null;

    /// <summary>Gets de instellingen van de machinevertaling (S-P5-102); null is uit.</summary>
    Jellyfin.Plugin.JellyLeon.Configuration.TranslationOptions? Vertaling => null;
}

/// <summary>De instellingen van Watch Together die de beheerpagina leest en schrijft (alleen opties uit F1.7).</summary>
/// <param name="Admission"><c>waarschuwen</c> of <c>blokkeren</c>.</param>
/// <param name="MaxParticipants">2 tot 20.</param>
/// <param name="LaneHoldMinutes">0 tot 120.</param>
/// <param name="RetentionHours">1 tot 72.</param>
/// <param name="SyncSeed">Of de webplugin syncwaarden mag zaaien.</param>
/// <param name="LaggardPolicy"><c>wachten</c> of <c>doorgaan_na_wachttijd</c>.</param>
/// <param name="LaggardGraceSeconds">3 tot 25.</param>
/// <param name="Guests">De gastaccounts.</param>
/// <param name="Kids">Per kind de verzorgers.</param>
internal sealed record WatchInstellingen(string Admission, int MaxParticipants, int LaneHoldMinutes, int RetentionHours, bool SyncSeed,
    string LaggardPolicy, int LaggardGraceSeconds, Guid[] Guests, (Guid Kind, Guid[] Verzorgers)[] Kids)
{
    /// <summary>Gets de ETag van deze stand (hash van de inhoud).</summary>
    public string Etag => "\"" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', Admission, MaxParticipants, LaneHoldMinutes,
        RetentionHours, SyncSeed, LaggardPolicy, LaggardGraceSeconds, string.Join(',', Guests.Order()),
        string.Join(',', Kids.OrderBy(k => k.Kind).Select(k => k.Kind + ":" + string.Join('+', k.Verzorgers.Order()))))))
        .AsSpan(0, 8)) + "\"";
}

/// <summary>Schakelaars uit de pluginconfiguratie (alleen aan/uit; nooit een geheim).</summary>
internal sealed class PluginModuleSwitches : IModuleSwitches
{
    private readonly PluginOpslag _opslag;
    private readonly System.Threading.Lock _configSlot = new();

    public PluginModuleSwitches(PluginOpslag opslag)
    {
        _opslag = opslag;
    }

    /// <summary>
    /// De configuratie, of null als het bestand of zijn map onveilig is (deel 1f, B1 optie A3: vóór elke lezing opnieuw
    /// getoetst; de server leest dat bestand en schrijft er bij een mislukte lezing een nieuw in, ook door een koppeling).
    /// Een fout bij het lezen of het opslaan door de server geeft ook null: nooit een ruwe fout in een gebeurtenis.
    /// </summary>
    private PluginConfiguration? Config
    {
        get
        {
            var plugin = Plugin.Instance;
            if (plugin is null)
            {
                return new PluginConfiguration();
            }

            try
            {
                JlPaths.EisVeiligConfiguratiebestand(_opslag.ConfiguratieBestand);
                return plugin.Configuration;
            }
            catch (Exception fout) when (fout is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                return null;
            }
        }
    }

    public string Etag => _opslag.Beschikbaar ? BerekenEtag(Config ?? throw Fouten.OpslagOnbeschikbaar()) : "\"storage-disabled\"";

    public static string BerekenEtag(PluginConfiguration config)
    {
        var stand = string.Join(';', config.Schakelaars().Select(s => s.Slug + "=" + (s.Schakelaar.Enabled ? "1" : "0")));
        return "\"" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(stand)).AsSpan(0, 8)) + "\"";
    }

    public PlannerOptions? Planner => Config?.Planner;

    public string? MediaGuardDeeplink => Config?.MediaGuard?.DeeplinkBasis;

    public TranslationOptions? Vertaling => Config?.Translation;

    // Zonder leesbare configuratie zaait niemand: de webplugin draait gezaaide waarden dan terug.
    public bool SyncSeedAan => Config is { } config && (config.WatchTogether?.SyncSeed?.Enabled ?? true);

    // BG-13: alles behalve doorgaan_na_wachttijd (ook onleesbaar) is wachten, het upstream-gedrag.
    public (string Beleid, int Wachttijd) Haperbeleid => (Config?.WatchTogether?.LaggardPolicy == "doorgaan_na_wachttijd" ? "doorgaan_na_wachttijd" : "wachten",
        Math.Clamp(Config?.WatchTogether?.LaggardGraceSeconds ?? 10, 3, 25));

    // BG-13: alles behalve blokkeren (ook onleesbaar) is waarschuwen; getallen worden naar hun bereik gebracht.
    public (string Admission, int MaxParticipants, int LaneHoldMinuten) Toelating => (Config?.WatchTogether?.Admission == "blokkeren" ? "blokkeren" : "waarschuwen",
        Math.Clamp(Config?.WatchTogether?.MaxParticipants ?? 8, 2, 20), Math.Clamp(Config?.WatchTogether?.GroupPauseLaneHoldMinutes ?? 30, 0, 120));

    public int GroepBewaarUren => Math.Clamp(Config?.WatchTogether?.GroupRetentionHours ?? 6, 1, 24 * 365);

    public WatchInstellingen LeesWatch()
    {
        var w = (Config ?? throw Fouten.OpslagOnbeschikbaar()).WatchTogether ?? new WatchTogetherOptions();
        return new WatchInstellingen(Toelating.Admission, Toelating.MaxParticipants, Toelating.LaneHoldMinuten, Math.Clamp(w.GroupRetentionHours, 1, 72),
            w.SyncSeed?.Enabled ?? true, Haperbeleid.Beleid, Haperbeleid.Wachttijd, [.. w.GuestUserIds ?? []],
            [.. (w.KidGuardians ?? []).Select(k => (k.KidUserId, (Guid[])[.. k.GuardianUserIds ?? []]))]);
    }

    public void ZetWatch(WatchInstellingen nieuw)
    {
        lock (_configSlot)
        {
            _ = _opslag.Paden;
            var plugin = Plugin.Instance ?? throw new InvalidOperationException("De plugin is nog niet geladen.");
            var config = Config ?? throw Fouten.OpslagOnbeschikbaar();
            var oud = config.WatchTogether ??= new WatchTogetherOptions();
            var (adm, max, hold, ret, zaad, beleid, tijd, gasten, kids) = (oud.Admission, oud.MaxParticipants, oud.GroupPauseLaneHoldMinutes, oud.GroupRetentionHours,
                oud.SyncSeed, oud.LaggardPolicy, oud.LaggardGraceSeconds, oud.GuestUserIds, oud.KidGuardians);
            (oud.Admission, oud.MaxParticipants, oud.GroupPauseLaneHoldMinutes, oud.GroupRetentionHours) = (nieuw.Admission, nieuw.MaxParticipants, nieuw.LaneHoldMinutes, nieuw.RetentionHours);
            oud.SyncSeed = new SyncSeedOptions { Enabled = nieuw.SyncSeed };
            (oud.LaggardPolicy, oud.LaggardGraceSeconds, oud.GuestUserIds) = (nieuw.LaggardPolicy, nieuw.LaggardGraceSeconds, nieuw.Guests);
            oud.KidGuardians = [.. nieuw.Kids.Select(k => new KidGuardianEntry { KidUserId = k.Kind, GuardianUserIds = k.Verzorgers })];
            try
            {
                SlaOp(plugin);
            }
            catch
            {
                (oud.Admission, oud.MaxParticipants, oud.GroupPauseLaneHoldMinutes, oud.GroupRetentionHours, oud.SyncSeed, oud.LaggardPolicy, oud.LaggardGraceSeconds,
                    oud.GuestUserIds, oud.KidGuardians) = (adm, max, hold, ret, zaad, beleid, tijd, gasten, kids);
                throw;
            }
        }
    }

    public void VerwijderGast(Guid gebruiker) => VerwijderUitLijst(gebruiker,
        c => c.WatchTogether?.GuestUserIds, (c, ids) => c.WatchTogether.GuestUserIds = ids);

    public System.Collections.Generic.IReadOnlyList<Guid> Verzorgers(Guid kind) =>
        Config?.WatchTogether?.KidGuardians?.Where(k => k.KidUserId == kind).SelectMany(k => k.GuardianUserIds ?? []).Where(id => id != kind).Distinct().ToArray() ?? [];

    public void VerwijderVerzorger(Guid gebruiker)
    {
        lock (_configSlot)
        {
            var config = Config ?? throw Fouten.OpslagOnbeschikbaar();
            if (Plugin.Instance is not { } plugin || config.WatchTogether?.KidGuardians is not { } oud
                || !oud.Any(k => k.KidUserId == gebruiker || k.GuardianUserIds?.Contains(gebruiker) == true))
            {
                return;
            }

            config.WatchTogether.KidGuardians = oud.Where(k => k.KidUserId != gebruiker)
                .Select(k => new KidGuardianEntry { KidUserId = k.KidUserId, GuardianUserIds = Array.FindAll(k.GuardianUserIds ?? [], id => id != gebruiker) })
                .ToArray();
            try
            {
                SlaOp(plugin);
            }
            catch
            {
                config.WatchTogether.KidGuardians = oud;
                throw;
            }
        }
    }

    public void VerwijderSegmentEditor(Guid gebruiker) => VerwijderUitLijst(gebruiker,
        c => c.SegmentEditors, (c, ids) => c.SegmentEditors = ids);

    private void VerwijderUitLijst(Guid gebruiker, Func<PluginConfiguration, Guid[]?> lees, Action<PluginConfiguration, Guid[]> zet)
    {
        lock (_configSlot)
        {
            var config = Config ?? throw Fouten.OpslagOnbeschikbaar();
            if (Plugin.Instance is { } plugin && lees(config) is { } ids && ids.Contains(gebruiker))
            {
                zet(config, Array.FindAll(ids, id => id != gebruiker));
                try
                {
                    SlaOp(plugin);
                }
                catch
                {
                    zet(config, ids);
                    throw;
                }
            }
        }
    }

    public bool IsGast(Guid gebruiker) => Config is not { } config || config.WatchTogether?.GuestUserIds?.Contains(gebruiker) == true;

    public bool HeeftGasten => (Config ?? throw Fouten.OpslagOnbeschikbaar()).WatchTogether?.GuestUserIds?.Length > 0;

    public bool IsSegmentEditor(Guid gebruiker) => Config?.SegmentEditors?.Contains(gebruiker) == true;

    public (int PerDag, int BewaarDagen) Meldingen =>
        (Math.Clamp(Config?.ReportRateLimitPerUserPerDay ?? 20, 0, 200), Math.Clamp(Config?.ReportRetentionDaysAfterHandled ?? 30, 7, 180));

    // Zonder leesbare configuratie: niets doorgeven en niets kalibreren.
    public (string Doorgeven, bool Leren) SegmentLeren => Config is { } c
        ? (c.AutoPropagateConfirmed is "off" or "apply_high_confidence" ? c.AutoPropagateConfirmed : "propose", c.LearningEnabled)
        : ("off", false);

    // Zonder leesbare configuratie of zonder getal de standaard 1,0 s; anders begrensd op 0 tot 5 s.
    public double OutroEofGuard => Config?.OutroEofGuardSeconds is double s && double.IsFinite(s) ? Math.Clamp(s, 0, 5) : Jellyfin.Plugin.JellyLeon.Modules.Segments.Beeld.Aftiteling.OutroEofGuardSeconds;

    public bool IsAan(string slug) => _opslag.Beschikbaar && Config is { } config && config.Schakelaars().Any(s => s.Slug == slug && s.Schakelaar.Enabled);

    internal AnimeOptions AnimeInstellingen() => Config?.Recommendations?.Anime ?? new AnimeOptions();

    // Zonder leesbare configuratie blijven de huishoudsignalen uit.
    internal HouseholdOptions HuishoudInstellingen() => _opslag.Beschikbaar ? Config?.Recommendations?.Household ?? new HouseholdOptions() : new HouseholdOptions();

    // Zonder leesbare configuratie geen toestemming voor evaluatie op de eigen kijkhistorie.
    internal EvaluationOptions EvaluatieInstellingen() => _opslag.Beschikbaar ? Config?.Recommendations?.Evaluation ?? new EvaluationOptions() : new EvaluationOptions();

    internal bool SimilarAan() => _opslag.Beschikbaar && Config?.Recommendations is { Enabled: true, Similar.Enabled: true };

    public void Zet(string slug, bool aan)
    {
        lock (_configSlot)
        {
            _ = _opslag.Paden;
            var plugin = Plugin.Instance ?? throw new InvalidOperationException("De plugin is nog niet geladen.");
            var config = Config ?? throw Fouten.OpslagOnbeschikbaar();
            config.Schakelaars().First(s => s.Slug == slug).Schakelaar.Enabled = aan;
            SlaOp(plugin);
        }
    }

    public void ZetOutroEofGuard(double seconden)
    {
        lock (_configSlot)
        {
            _ = _opslag.Paden;
            var plugin = Plugin.Instance ?? throw new InvalidOperationException("De plugin is nog niet geladen.");
            var config = Config ?? throw Fouten.OpslagOnbeschikbaar();
            config.OutroEofGuardSeconds = Math.Clamp(seconden, 0, 5);
            SlaOp(plugin);
        }
    }

    public void ZetVertaling(TranslationOptions nieuw)
    {
        lock (_configSlot)
        {
            _ = _opslag.Paden;
            var plugin = Plugin.Instance ?? throw new InvalidOperationException("De plugin is nog niet geladen.");
            var config = Config ?? throw Fouten.OpslagOnbeschikbaar();
            var vorige = config.Translation;
            config.Translation = nieuw;
            try
            {
                SlaOp(plugin);
            }
            catch
            {
                config.Translation = vorige;
                throw;
            }
        }
    }

    private void SlaOp(Plugin plugin)
    {
        try
        {
            JlPaths.EisVeiligConfiguratiebestand(_opslag.ConfiguratieBestand);
            plugin.SaveConfiguration();
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            throw Fouten.OpslagOnbeschikbaar();
        }
    }
}
