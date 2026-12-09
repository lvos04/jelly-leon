using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;

namespace Jellyfin.Plugin.JellyLeon.Core.Planner;

/// <summary>Kostenklasse van een jobtype (plan §10.7). Onbekend werk telt als zwaar.</summary>
internal enum Kostenklasse
{
    /// <summary>Kost niets: leest alleen wat de server al weet, opent geen mediabestand.</summary>
    Geen,

    /// <summary>Licht rekenwerk in het serverproces, zonder mediabestand te lezen.</summary>
    CpuLicht,

    /// <summary>Leest of analyseert mediabestanden: alleen via de werker, hooguit één tegelijk.</summary>
    Zwaar,
}

/// <summary>
/// Het ene vensterbeleid voor al het batchwerk (ADR-0018 punt 1), uit de pluginconfiguratie (<c>Planner</c>), nooit per
/// module. Hele uren in lokale tijd; begin gelijk aan einde is de hele dag. Met <see cref="AlleenVenster"/> uit mag zwaar
/// werk ook buiten het venster, maar alleen "bij rust" (de andere regels blijven gelden).
/// </summary>
internal sealed record PlannerVenster(int BeginUur, int EindUur, bool AlleenVenster)
{
    /// <summary>Het nachtvenster van het plan (23:00–07:00, gelijk aan het AV1-venster van MediaGuard), alleen daarbinnen.</summary>
    public static readonly PlannerVenster Standaard = new(23, 7, true);

    public string Tekst => string.Create(CultureInfo.InvariantCulture, $"{BeginUur:00}:00-{EindUur:00}:00");

    /// <summary>De lengte van het venster in seconden per dag (begin gelijk aan einde: de hele dag).</summary>
    public int Seconden => (BeginUur == EindUur ? 24 : (EindUur - BeginUur + 24) % 24) * 3600;

    /// <summary>Het venster uit de configuratie; een ontbrekende of ongeldige instelling geeft het standaardvenster.</summary>
    public static PlannerVenster Uit(PlannerOptions? opties) =>
        opties is null || opties.WindowStartHour is < 0 or > 23 || opties.WindowEndHour is < 0 or > 23
            ? Standaard
            : new(opties.WindowStartHour, opties.WindowEndHour, opties.WindowOnly);

    public bool Bevat(TimeOnly lokaal) => BeginUur == EindUur
        || (BeginUur < EindUur ? lokaal.Hour >= BeginUur && lokaal.Hour < EindUur : lokaal.Hour >= BeginUur || lokaal.Hour < EindUur);
}

/// <summary>
/// Alles wat de planner meet voordat hij beslist. Onbekend is nooit "in orde". <paramref name="OpDeNas"/> is standaard
/// waar: alleen een uitdrukkelijk gemarkeerde ontwikkelmachine mag zonder bekende MediaGuard-status batch draaien.
/// <paramref name="Budget"/> is het batchbesluit van de ene <see cref="BudgetBeslisser"/> (bezetting van GPU en CPU).
/// </summary>
internal sealed record PlannerStand(
    DateTimeOffset Nu,
    TimeOnly LokaleTijd,
    int Sessies,
    int SoftwareTranscodes,
    DateTimeOffset RustSinds,
    MgStatus MediaGuard,
    bool MediaGuardGepauzeerd,
    BudgetBesluit Budget,
    MountCheck.Uitkomst Media,
    bool WerkerKlaar,
    bool LeesfoutenOpen,
    long? CgroupMargeBytes,
    bool MediaGuardNoodstop = false,
    bool OpDeNas = true,
    PlannerVenster? Venster = null);

/// <summary>De uitkomst: mag zwaar werk, mag licht werk, en alle redenen waarom niet (vaste woorden).</summary>
internal sealed record PlannerBesluit(bool Zwaar, bool Licht, string Reden, IReadOnlyList<string> Redenen);

/// <summary>
/// De regels van de ene planner (B03-018, plan §10.7), zonder toestand en zonder klok: dezelfde stand geeft altijd
/// hetzelfde besluit. Modules beslissen hier niets; zij leveren alleen jobtype, kostenklasse en prioriteit.
/// </summary>
internal static class PlannerRegels
{
    /// <summary>Hooguit één zware taak tegelijk.</summary>
    public const int MaxZwareTaken = 1;

    /// <summary>Hooguit twee threads voor al het batchwerk samen.</summary>
    public const int MaxThreads = 2;

    /// <summary>Hooguit 1 GiB werkgeheugen voor al het batchwerk samen.</summary>
    public const long MaxBatchBytes = 1024L * 1024 * 1024;

    /// <summary>Een zware taak staat binnen zoveel seconden stil na het begin van een kijksessie.</summary>
    public const int PauzeBinnenSeconden = 5;

    /// <summary>Pas na zoveel minuten zonder kijken gaat batchwerk verder (besluit Q3).</summary>
    public const int HervatNaMinuten = 10;

    /// <summary>Marge die "nu analyseren" van een beheerder eist: <c>memory.max − memory.current</c>.</summary>
    public const long BeheerMargeBytes = 1024L * 1024 * 1024;

    /// <summary>Begin van het nachtvenster (gelijk aan het AV1-venster van MediaGuard), lokale tijd van de server.</summary>
    public static readonly TimeOnly VensterBegin = new(23, 0);

    /// <summary>Einde van het nachtvenster, lokale tijd van de server.</summary>
    public static readonly TimeOnly VensterEinde = new(7, 0);

    /// <summary>
    /// De omgevingsvariabele die een ontwikkelmachine markeert (waarde <c>1</c>). Zonder haar geldt de regel van de NAS:
    /// zolang Δ-MG-AUTH ontbreekt is MediaGuard daar onbekend en draait er geen batch.
    /// </summary>
    public const string OntwikkelVlag = "JELLY_LEON_ONTWIKKELMACHINE";

    /// <summary>Meetmarge boven <see cref="MaxThreads"/> rekenende kernen (afronding van CPU-tijd per meetinterval).</summary>
    public const double KernMarge = 0.2;

    /// <summary>
    /// Toetst één meting van al het batchwerk aan de grenzen. "Twee threads" is: hooguit twee kernen tegelijk aan het
    /// rekenen (<paramref name="kernen"/> = CPU-tijd per seconde; null bij de eerste meting). Ook niet gezette grenzen
    /// (nice 19, ionice idle, affiniteit van hooguit twee kernen) tellen als overschrijding. Null: binnen de grenzen.
    /// </summary>
    public static string? Overschrijding(double? kernen, long rssBytes, int nice, string ionice, int affiniteit)
    {
        if (nice < 19 || ionice != "idle" || affiniteit > MaxThreads)
        {
            return "grenzen_niet_gezet";
        }

        if (rssBytes > MaxBatchBytes)
        {
            return "geheugen_boven_grens";
        }

        return kernen > MaxThreads + KernMarge ? "threads_boven_grens" : null;
    }

    public static bool InVenster(TimeOnly lokaal) => lokaal >= VensterBegin || lokaal < VensterEinde;

    /// <summary>Op de NAS, tenzij de omgeving uitdrukkelijk een ontwikkelmachine meldt (fail-closed).</summary>
    public static bool OpDeNas(Func<string, string?> omgeving) => omgeving(OntwikkelVlag) != "1";

    /// <summary>De afnemer (bestandspas) van een zwaar jobtype; null als het jobtype geen bestandspas vraagt.</summary>
    public static string? Afnemer(string jobType) =>
        jobType.StartsWith("subtitle.", StringComparison.Ordinal) ? "F3"
        : jobType.StartsWith("quality.", StringComparison.Ordinal) ? "F4"
        : jobType.StartsWith("segments.", StringComparison.Ordinal) ? "F6"
        : null;

    /// <summary>
    /// Toetst een kostenschatting aan de grenzen van al het batchwerk (B03-078: hooguit twee threads, 1080p tot 200 MiB,
    /// 4K tot 768 MiB, alles onder <see cref="MaxBatchBytes"/>). Null: binnen de grenzen.
    /// </summary>
    public static string? KostenAfwijking(TaakKosten kosten) =>
        kosten.Threads is < 1 or > MaxThreads ? "threads"
        : kosten.PerCodec.Count == 0 || kosten.PerCodec.Any(c => c.GeheugenBytes <= 0 || c.GeheugenBytes > MaxBatchBytes || c.CpuSPerMediaS < 0
            || c.GeheugenBytes > (c.Codecklasse.EndsWith("_4k", StringComparison.Ordinal) ? Max4kBytes : Max1080pBytes)) ? "geheugen"
        : null;

    /// <summary>Geheugenklasse voor 1080p (B03-078).</summary>
    public const long Max1080pBytes = 200L * 1024 * 1024;

    /// <summary>Geheugenklasse voor 4K (B03-078).</summary>
    public const long Max4kBytes = 768L * 1024 * 1024;

    /// <summary>De kostenklasse van een jobtype. Wat hier niet staat is zwaar: nooit per ongeluk overdag draaien.</summary>
    public static Kostenklasse Kosten(string jobType) => jobType switch
    {
        "quality.inventory" => Kostenklasse.Geen,
        "quality.dialogue_contrast" => Kostenklasse.CpuLicht, // leest alleen de gedeelde spraakkaart uit de featurecache, geen mediabestand
        "rec.rebuild" => Kostenklasse.CpuLicht,
        "metadata.scan" => Kostenklasse.CpuLicht,
        "segments.align" or "segments.classify" => Kostenklasse.CpuLicht,
        "subtitle.scene_index" => Kostenklasse.CpuLicht, // B03-008: featurecache en kleine .srt-bestanden, nooit een mediabestand of tool
        _ => Kostenklasse.Zwaar,
    };

    /// <summary>
    /// Is Δ-MG-AUTH (MediaGuard ziet ook Jelly Leon-sessies) klaar? Tot dan start de planner op de NAS geen F6-batch
    /// (BOUWPLAN F6.10, pauzereden <c>mg_auth_missing</c>).
    /// shortcut: een vaste waarde; omzetten (met een meting of instelling) zodra Δ-MG-AUTH op de NAS bewezen is (S-P2-610).
    /// </summary>
    public static readonly bool MgAuthKlaar = false;

    /// <summary>
    /// Een jobtype met een eigen werkertaak van hetzelfde woord (geen bestandspas) waarvan de module het antwoord overneemt:
    /// <c>subtitle.inventory</c> (B03-041), <c>subtitle.sync</c> (B03-042) en <c>subtitle.translate</c> (S-P5-104, voert de module zelf uit).
    /// </summary>
    public static bool IsTekstTaak(string jobType) => jobType is "subtitle.inventory" or "subtitle.sync" or "subtitle.translate";

    /// <summary>
    /// Het niveau van de kwaliteitspas (werkertaak <c>kwaliteit</c>) van een jobtype, of null: <c>quality.structure</c> is niveau 1,
    /// <c>quality.sample</c> is niveau 1,5 (S-G3-11), <c>quality.full_pass</c> is niveau 2 (S-G3-12: één brok van 10 min vanaf
    /// <see cref="BatchTaak.Van"/>) en de verificatierun <c>quality.verify</c> is <c>verify</c> (S-G3-14: probe, staart en één venster van
    /// 20 s vanaf <see cref="BatchTaak.Van"/>, met één thread).
    /// </summary>
    public static string? KwaliteitNiveau(string jobType) => jobType switch
    {
        "quality.structure" => "1",
        "quality.sample" => "1.5",
        "quality.full_pass" => "2",
        "quality.verify" => "verify",
        _ => null,
    };

    /// <summary>De beeldpasfase van een jobtype voor de werker (<c>staart</c> of <c>vensters</c>), of null.</summary>
    public static string? BeeldFase(string jobType) => jobType switch
    {
        BatchTaak.StaartJob => "staart",
        BatchTaak.BeeldJob => "vensters",
        _ => null,
    };

    /// <summary>
    /// Een reden die alleen dit jobtype tegenhoudt (naast <see cref="Beslis"/>), of null. Op de NAS houdt het ontbreken van
    /// Δ-MG-AUTH al het F6-werk tegen.
    /// </summary>
    public static string? Tegengehouden(string jobType, bool opDeNas) =>
        opDeNas && !MgAuthKlaar && Afnemer(jobType) == "F6" ? "mg_auth_missing" : null;

    public static bool Mag(PlannerBesluit besluit, Kostenklasse klasse) => klasse switch
    {
        Kostenklasse.Geen => true,
        Kostenklasse.CpuLicht => besluit.Licht,
        _ => besluit.Zwaar,
    };

    /// <summary>
    /// Beslist. <paramref name="beheerderNu"/> is het uitdrukkelijke verzoek "nu analyseren" van een beheerder: de enige
    /// uitzondering op "elke kijksessie pauzeert", en alleen met genoeg geheugenmarge en zonder software-transcode.
    /// </summary>
    public static PlannerBesluit Beslis(PlannerStand stand, bool beheerderNu = false)
    {
        var hard = new List<string>();
        if (stand.LeesfoutenOpen)
        {
            hard.Add("leesfouten");
        }

        if (stand.MediaGuardNoodstop)
        {
            hard.Add("mediaguard_noodstop");
        }

        if (stand.Media == MountCheck.Uitkomst.Schrijfbaar)
        {
            hard.Add("media_schrijfbaar");
        }
        else if (stand.Media == MountCheck.Uitkomst.Onbekend)
        {
            hard.Add("media_onbekend");
        }

        switch (stand.MediaGuard)
        {
            case MgStatus.Ok:
                if (stand.MediaGuardGepauzeerd)
                {
                    hard.Add("mediaguard_gepauzeerd");
                }

                break;
            case MgStatus.Geweigerd:
                hard.Add("mediaguard_geweigerd");
                break;
            case MgStatus.Onbereikbaar:
                hard.Add("mediaguard_onbereikbaar");
                break;
            default:
                // Buiten de NAS (uitdrukkelijk gemarkeerd) is "onbekend" geen stilstand: daar is geen MediaGuard te bewaken.
                if (stand.OpDeNas)
                {
                    hard.Add("mediaguard_onbekend");
                }

                break;
        }

        if (stand.SoftwareTranscodes > 0)
        {
            hard.Add("software_transcode");
        }

        var kijken = new List<string>();
        var uitzondering = false;
        if (stand.Sessies > 0)
        {
            if (!beheerderNu)
            {
                kijken.Add("actieve_sessie");
            }
            else if (stand.CgroupMargeBytes is not long marge)
            {
                kijken.Add("marge_onbekend");
            }
            else if (marge < BeheerMargeBytes)
            {
                kijken.Add("marge_te_klein");
            }
            else
            {
                uitzondering = true;
            }
        }
        else if (!beheerderNu && stand.Nu - stand.RustSinds < TimeSpan.FromMinutes(HervatNaMinuten))
        {
            kijken.Add("wacht_na_kijken");
        }

        var licht = new List<string>(hard);
        licht.AddRange(kijken);
        var zwaar = new List<string>(licht);
        if (!stand.WerkerKlaar)
        {
            zwaar.Add("werker_niet_beschikbaar");
        }

        // De bezetting van GPU en CPU (live, MediaGuard-lanes) beslist alleen de budgetbeslisser.
        if (stand.Budget.BatchNode != "cpu" && !zwaar.Contains(stand.Budget.Reden))
        {
            zwaar.Add(stand.Budget.Reden);
        }

        var venster = stand.Venster ?? PlannerVenster.Standaard;
        if (!beheerderNu && venster.AlleenVenster && !venster.Bevat(stand.LokaleTijd))
        {
            zwaar.Add("buiten_venster");
        }

        var vrij = uitzondering || beheerderNu ? "beheerder_nu" : "vrij";
        var reden = zwaar.Count > 0 ? zwaar[0] : vrij;
        return new PlannerBesluit(zwaar.Count == 0, licht.Count == 0, reden, zwaar);
    }
}
