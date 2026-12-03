using System.Collections.Generic;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.JellyLeon.Configuration;

/// <summary>Schakelaar van één module. Standaard uit.</summary>
public class ModuleSwitch
{
    /// <summary>Gets or sets a value indicating whether de module aan staat.</summary>
    public bool Enabled { get; set; }
}

/// <summary>De module staat standaard uit. Na inschakelen doet de lokale Similar-provider mee.</summary>
public sealed class RecommendationsOptions : ModuleSwitch
{
    /// <summary>Gets or sets de herkenning van anime binnen de toegankelijke bibliotheken.</summary>
    public AnimeOptions Anime { get; set; } = new();

    /// <summary>Gets or sets de afzonderlijke schakelaar voor Meer zoals dit.</summary>
    public ModuleSwitch Similar { get; set; } = new() { Enabled = true };

    /// <summary>Gets or sets de huishoudsignalen. Standaard uit; daarnaast is per gebruiker een opt-in nodig (BG-16).</summary>
    public HouseholdOptions Household { get; set; } = new();

    /// <summary>Gets or sets de evaluatie op de eigen kijkhistorie. Standaard zonder toestemming (besluit O-7).</summary>
    public EvaluationOptions Evaluation { get; set; } = new();
}

/// <summary>Evaluatie van de aanbevelingen op de lokale kijkhistorie (B03-035).</summary>
public sealed class EvaluationOptions
{
    /// <summary>Gets or sets a value indicating whether de beheerder toestemming gaf voor evaluatie op de lokale kijkhistorie.</summary>
    public bool LocalHistoryConsent { get; set; }
}

/// <summary>Huishoudsignalen voor aanbevelingen (B03-034). Een item telt pas mee als minstens k andere delers het keken.</summary>
public sealed class HouseholdOptions : ModuleSwitch
{
    /// <summary>Gets or sets k: het minimale aantal andere opt-in-delers (3 tot en met 10).</summary>
    public int MinimumSharers { get; set; } = 3;
}

/// <summary>Herkenning van anime voor de klassieke aanbevelingen.</summary>
public sealed class AnimeOptions
{
    /// <summary>Gets or sets de als anime gemarkeerde bibliotheken.</summary>
    public System.Guid[] LibraryIds { get; set; } = [];

    /// <summary>Gets or sets de genrenamen die anime aanduiden.</summary>
    public string[] GenreNames { get; set; } = ["Anime"];
}

/// <summary>Instellingen voor Watch Together. Een ingestelde gast vereist de conservatieve zelftest.</summary>
public class WatchTogetherOptions : ModuleSwitch
{
    /// <summary>Gets or sets de door de beheerder aangewezen gastaccounts.</summary>
    public System.Guid[] GuestUserIds { get; set; } = [];

    /// <summary>Gets or sets per kind de verzorgers (WatchTogether.KidGuardians). Leeg betekent: alleen volwassen beheerders.</summary>
    public KidGuardianEntry[] KidGuardians { get; set; } = [];

    /// <summary>Gets or sets de bewaartermijn van beëindigde groepen in uren.</summary>
    public int GroupRetentionHours { get; set; } = 6;

    /// <summary>Gets or sets het zaaien van gemeten syncwaarden door de webplugin.</summary>
    public SyncSeedOptions SyncSeed { get; set; } = new();

    /// <summary>Gets or sets het haperbeleid dat een nieuwe groep krijgt (B03-025): <c>wachten</c> (upstream, 30 s; standaard volgens BG-13) of <c>doorgaan_na_wachttijd</c>.</summary>
    public string LaggardPolicy { get; set; } = "wachten";

    /// <summary>Gets or sets de wachttijd in seconden van <c>doorgaan_na_wachttijd</c> voor een nieuwe groep (3–25, standaard 10).</summary>
    public int LaggardGraceSeconds { get; set; } = 10;
}

/// <summary>De verzorgers van één kind (B03-023). XML kent geen map, daarom een lijst van paren.</summary>
public sealed class KidGuardianEntry
{
    /// <summary>Gets or sets het gebruikers-ID van het kind.</summary>
    public System.Guid KidUserId { get; set; }

    /// <summary>Gets or sets de gebruikers-ID's van de verzorgers van dit kind.</summary>
    public System.Guid[] GuardianUserIds { get; set; } = [];
}

/// <summary>Of de webplugin per apparaat gemeten syncwaarden mag zaaien. Uit betekent: gezaaide, ongewijzigde waarden terugdraaien.</summary>
public sealed class SyncSeedOptions
{
    /// <summary>Gets or sets a value indicating whether zaaien is toegestaan.</summary>
    public bool Enabled { get; set; } = true;
}

/// <summary>Instellingen van de MediaGuard-viewerclient (plan §10.5). Nooit een sleutel: die beheert de Hub (BG-04).</summary>
public class MediaGuardOptions
{
    /// <summary>Gets or sets het aantal seconden tussen twee peilingen van dezelfde route.</summary>
    public int PollSeconds { get; set; } = 20;

    /// <summary>Gets or sets het aantal minuten tussen twee controles van rol en koppeling.</summary>
    public int LinkCheckMinutes { get; set; } = 60;

    /// <summary>Gets or sets het webadres van MediaGuard waarmee een deeplink naar de beheerder begint; leeg = geen deeplink. Alleen voor een link, nooit voor een aanroep.</summary>
    public string? DeeplinkBasis { get; set; }
}

/// <summary>Instellingen van de batchplanner (ADR-0018). De pauze bij afspelen is niet uit te zetten.</summary>
public class PlannerOptions
{
    /// <summary>Gets or sets het beginuur van het batchvenster (lokale tijd, 0–23).</summary>
    public int WindowStartHour { get; set; } = 23;

    /// <summary>Gets or sets het einduur van het batchvenster (lokale tijd, 0–23).</summary>
    public int WindowEndHour { get; set; } = 7;

    /// <summary>Gets or sets a value indicating whether batch alleen binnen het venster mag draaien.</summary>
    public bool WindowOnly { get; set; } = true;
}

/// <summary>
/// Configuratie van de Jelly Leon-plugin. Bevat uitsluitend schakelaars en instellingen; geheimen en de gepinde
/// Hub-sleutelset staan in de geheimenmap en nooit in dit XML-bestand (plan §10.9).
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets de schakelaar van module Devices.</summary>
    public ModuleSwitch Devices { get; set; } = new();

    /// <summary>Gets or sets de schakelaar van module Quality.</summary>
    public ModuleSwitch Quality { get; set; } = new();

    /// <summary>Gets or sets de instellingen van de module Recommendations.</summary>
    public RecommendationsOptions Recommendations { get; set; } = new();

    /// <summary>Gets or sets de schakelaar voor segmenten.</summary>
    public ModuleSwitch Segments { get; set; } = new();

    /// <summary>Gets or sets de aangewezen volwassen segmenteditors. Het kinderbeleid blijft leidend.</summary>
    public System.Guid[] SegmentEditors { get; set; } = [];

    /// <summary>Gets or sets de schakelaar van module Metadata (externe ID's, afleveringskoppeling, correcties; B03-006).</summary>
    public ModuleSwitch Metadata { get; set; } = new();

    /// <summary>Gets or sets de schakelaar van module Subtitles (inventaris en NL-dekking, alleen lezen).</summary>
    public ModuleSwitch Subtitles { get; set; } = new();

    /// <summary>Gets or sets de Watch Together-schakelaar en gastinstelling.</summary>
    public WatchTogetherOptions WatchTogether { get; set; } = new();

    /// <summary>Gets or sets de instellingen van de MediaGuard-viewerclient.</summary>
    public MediaGuardOptions MediaGuard { get; set; } = new();

    /// <summary>Gets or sets de instellingen van de batchplanner.</summary>
    public PlannerOptions Planner { get; set; } = new();

    /// <summary>Alle schakelaars met hun slug, in vaste volgorde.</summary>
    /// <returns>De paren van slug en schakelaar.</returns>
    internal IEnumerable<(string Slug, ModuleSwitch Schakelaar)> Schakelaars()
    {
        yield return ("devices", Devices ??= new ModuleSwitch());
        yield return ("metadata", Metadata ??= new ModuleSwitch());
        yield return ("quality", Quality ??= new ModuleSwitch());
        yield return ("recommendations", Recommendations ??= new RecommendationsOptions());
        yield return ("segments", Segments ??= new ModuleSwitch());
        yield return ("subtitles", Subtitles ??= new ModuleSwitch());
        yield return ("watch", WatchTogether ??= new WatchTogetherOptions());
    }
}
