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

    /// <summary>Gets or sets het maximum aantal deelnemers per groep (2–20, standaard 8; B03-025).</summary>
    public int MaxParticipants { get; set; } = 8;

    /// <summary>Gets or sets <c>waarschuwen</c> (standaard, BG-13) of <c>blokkeren</c>: alleen die opt-in kan een groepstart vanuit Jelly Leon-web tegenhouden; een stock-client nooit.</summary>
    public string Admission { get; set; } = "waarschuwen";

    /// <summary>Gets or sets hoeveel minuten een groepspauze de lane van elke transcoderende deelnemer vasthoudt (0–120, standaard 30; 0 = niet vasthouden).</summary>
    public int GroupPauseLaneHoldMinutes { get; set; } = 30;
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

/// <summary>
/// Instellingen van de machinevertaling (F3.7, S-P5-102, ADR-0053). Standaard uit. Het geheim van de vertaalmotor staat nooit
/// hier: alleen in de geheimenmap (<c>mt.secret</c>, 0600), in te stellen via <c>PUT /media/v1/subtitles/engine/secret</c>.
/// </summary>
public class TranslationOptions
{
    /// <summary>Gets or sets a value indicating whether vertalen aan staat (standaard uit).</summary>
    public bool TranslationEnabled { get; set; }

    /// <summary>Gets or sets de motor: <c>none</c>, <c>mt_app</c> of <c>ollama</c> (experimenteel, zonder gemeten budget altijd 501).</summary>
    public string Engine { get; set; } = "none";

    /// <summary>Gets or sets het adres van de vertaalapp; alleen loopback, RFC 1918 of ULA (bij gebruik en per verbinding gecontroleerd).</summary>
    public string? EngineUrl { get; set; }

    /// <summary>Gets or sets de vastgelegde sha256 van het modelartefact; wijkt <c>artifact_sha256</c> van de motor af, dan wordt hij niet gebruikt.</summary>
    public string? EngineModelSha256 { get; set; }

    /// <summary>Gets or sets a value indicating whether de experimentele taalmodelroute aan staat (standaard uit; zonder gemeten budget 501).</summary>
    public bool EnableExperimentalLlmRoute { get; set; }

    /// <summary>Gets or sets a value indicating whether de beheerder akkoord gaat met de naamsvermelding van het model (CC-BY 4.0); zonder akkoord blijft vertalen uit.</summary>
    public bool AttributionAccepted { get; set; }

    /// <summary>Gets or sets a value indicating whether een vertaling boven de drempel zonder beoordeling gepubliceerd wordt. Standaard uit (BG-20); aan kan alleen met een kalibratie die het toestaat.</summary>
    public bool AutoPublish { get; set; }

    /// <summary>Gets or sets de publicatiedrempel (0,50–0,95; startwaarde 0,80, F3.3.10).</summary>
    public double MinQualityScore { get; set; } = 0.80;

    /// <summary>Gets or sets de afkeurgrens (0,30 tot <see cref="MinQualityScore"/>; startwaarde 0,60).</summary>
    public double RejectBelowScore { get; set; } = 0.60;

    /// <summary>Gets or sets het aantal "slecht"-stemmen waarna een gepubliceerde vertaling terug naar te_beoordelen gaat (1–10; startwaarde 2, F3.5.2).</summary>
    public int FeedbackReviewThreshold { get; set; } = 2;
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

    /// <summary>Gets or sets het maximum aantal "Klopt niet"-meldingen per gebruiker per 24 uur (0 tot 200; standaard 20).</summary>
    public int ReportRateLimitPerUserPerDay { get; set; } = 20;

    /// <summary>Gets or sets hoeveel dagen een afgehandelde melding bewaard blijft (7 tot 180; standaard 30).</summary>
    public int ReportRetentionDaysAfterHandled { get; set; } = 30;

    /// <summary>
    /// Gets or sets hoe een bevestigde segmentgrens naar de andere afleveringen van dezelfde variant gaat (F6.3.7):
    /// <c>propose</c> (standaard; alleen een voorstel in de reviewlijst), <c>apply_high_confidence</c> (direct bij een
    /// uitlijningszekerheid van ten minste 0,9) of <c>off</c>. Een onbekende waarde werkt als <c>propose</c>.
    /// </summary>
    public string AutoPropagateConfirmed { get; set; } = "propose";

    /// <summary>Gets or sets a value indicating whether bevestigde correcties van editors doorgegeven en gekalibreerd worden (F6.3.7).</summary>
    public bool LearningEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets hoeveel seconden een Outro minstens vóór het einde van het bestand eindigt (F6.7, 0 tot 5; standaard 1,0;
    /// desktop #1304). Een waarde buiten het bereik wordt begrensd; geen getal werkt als de standaard.
    /// </summary>
    public double OutroEofGuardSeconds { get; set; } = 1.0;

    /// <summary>Gets or sets de schakelaar van module Metadata (externe ID's, afleveringskoppeling, correcties; B03-006).</summary>
    public ModuleSwitch Metadata { get; set; } = new();

    /// <summary>Gets or sets de schakelaar van module LiveTv (overlapmelding, opnamestatus, bewaartermijn; B03-012).</summary>
    public ModuleSwitch LiveTv { get; set; } = new();

    /// <summary>Gets or sets de schakelaar van module Subtitles (inventaris en NL-dekking, alleen lezen).</summary>
    public ModuleSwitch Subtitles { get; set; } = new();

    /// <summary>
    /// Gets or sets het beleid voor onthouden spoorkeuzes bij een ondertitelpublicatie (F3.4.4, BG-21). Alleen <c>hold</c> bestaat:
    /// niets schrijven in gebruikersgegevens; een publicatie die een keuze zou laten verspringen wacht op de beheerder. De
    /// configuratieroute (JSON) weigert <c>reset</c> en <c>remap</c> met een 400 (<see cref="AlleenHold"/>); een andere waarde in de
    /// XML werkt als <c>hold</c> (de publicatie kent geen ander beleid).
    /// </summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(AlleenHold))]
    public string RememberedSelectionPolicy { get; set; } = "hold";

    /// <summary>Gets or sets de instellingen van de machinevertaling (standaard uit; nooit het geheim).</summary>
    public TranslationOptions Translation { get; set; } = new();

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
        yield return ("livetv", LiveTv ??= new ModuleSwitch());
        yield return ("metadata", Metadata ??= new ModuleSwitch());
        yield return ("quality", Quality ??= new ModuleSwitch());
        yield return ("recommendations", Recommendations ??= new RecommendationsOptions());
        yield return ("segments", Segments ??= new ModuleSwitch());
        yield return ("subtitles", Subtitles ??= new ModuleSwitch());
        yield return ("watch", WatchTogether ??= new WatchTogetherOptions());
    }
}

/// <summary>
/// BG-21: de configuratieroute van Jellyfin (JSON) accepteert voor <see cref="PluginConfiguration.RememberedSelectionPolicy"/> alleen
/// <c>hold</c>. De <see cref="System.ArgumentException"/> wordt in de route een 400; de XML-lezer bij het starten gebruikt deze
/// converter niet, zodat een afwijkende waarde daar nooit de hele configuratie terugzet.
/// </summary>
public sealed class AlleenHold : System.Text.Json.Serialization.JsonConverter<string>
{
    /// <summary>Gets a value indicating whether ook <c>null</c> langs <see cref="Read"/> gaat (anders zou null de policy leegmaken).</summary>
    public override bool HandleNull => true;

    /// <inheritdoc />
    public override string Read(ref System.Text.Json.Utf8JsonReader reader, System.Type typeToConvert, System.Text.Json.JsonSerializerOptions options)
    {
        var waarde = reader.TokenType == System.Text.Json.JsonTokenType.String ? reader.GetString() : null;
        return waarde == "hold" ? waarde
            : throw new System.ArgumentException("RememberedSelectionPolicy kent alleen 'hold' (BG-21); reset en remap zijn niet toegestaan.", nameof(reader));
    }

    /// <inheritdoc />
    public override void Write(System.Text.Json.Utf8JsonWriter writer, string value, System.Text.Json.JsonSerializerOptions options)
    {
        System.ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue("hold"); // ook als een oude XML iets anders bevat: de volgende JSON-POST blijft geldig
    }
}
