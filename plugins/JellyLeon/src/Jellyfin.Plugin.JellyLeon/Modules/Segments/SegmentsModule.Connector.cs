using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments;

/// <summary>
/// De bijdrage van F6 aan planner en connector (S-G4-17, B03-078; BOUWPLAN F6.5.5 en F6.5.6): de kostenschatting per
/// jobtype, de itemtypen <c>segment_coverage</c> en <c>segment_review</c> (alleen aantallen en ondoorzichtige ID's) en de
/// events via de ene outbox, alleen met de velden uit <see cref="EventVelden"/>.
/// </summary>
internal sealed partial class SegmentsModule
{
    public const string CoverageType = "segment_coverage";
    public const string ReviewType = "segment_review";
    public const string AnalyseKlaarEvent = "media.segment_analysis.completed";
    public const string WezenEvent = "media.segment_orphans.frozen";

    /// <summary>Lage prioriteit: F6 gaat na het werk van de andere modules.</summary>
    public const int PrioriteitLaag = -1;

    private const long MiB = 1024 * 1024;

    /// <summary>
    /// De kostenschatting per jobtype en codecklasse (B03-078), een bovengrens. CPU-seconden per mediaseconde: beeldpas uit
    /// de meting van B03-073 (4a; 4b plus 4c, naar boven afgerond), audio uit S-G2-42. Geheugen: de geheugenklasse (1080p tot
    /// 200 MiB, 4K tot 768 MiB), niet de gemeten piek.
    /// shortcut: uitlijning en indeling (licht, in het serverproces) zijn nog niet gemeten (JLT-58 NIET GEMETEN); vervang de
    /// waarden door de meting in het meetslot zodra die er is.
    /// </summary>
    public IReadOnlyList<TaakKosten> Kosten { get; } =
    [
        new("segments.audio", 2, PrioriteitLaag, [new("h264_1080p", 200 * MiB, 0.011), new("hevc10_4k", 200 * MiB, 0.011)]),
        new(BatchTaak.StaartJob, 2, PrioriteitLaag, [new("h264_1080p", 200 * MiB, 0.048), new("hevc10_4k", 768 * MiB, 0.145)]),
        new(BatchTaak.BeeldJob, 2, PrioriteitLaag, [new("h264_1080p", 200 * MiB, 0.75), new("hevc10_4k", 768 * MiB, 5.7)]),
        new("segments.align", 1, PrioriteitLaag, [new("h264_1080p", 64 * MiB, 0.001), new("hevc10_4k", 64 * MiB, 0.001)]),
        new("segments.classify", 1, PrioriteitLaag, [new("h264_1080p", 64 * MiB, 0.001), new("hevc10_4k", 64 * MiB, 0.001)]),
    ];

    /// <summary>F6.5.5: per event de toegestane velden (true = verplicht) met hun soort waarde. Een titel of pad is een onbekend veld.</summary>
    internal static readonly IReadOnlyDictionary<string, (string Veld, bool Verplicht, Func<JsonNode?, bool> Geldig)[]> EventVelden =
        new Dictionary<string, (string, bool, Func<JsonNode?, bool>)[]>(StringComparer.Ordinal)
        {
            [AnalyseKlaarEvent] =
            [
                ("scope", true, n => Woord(n, "library")), ("items_analyzed", true, Aantal), ("published", true, Gepubliceerd),
                ("review_needed", true, Aantal), ("postcredit_guards_applied", true, Aantal), ("duration_s", true, Aantal), ("backlog", true, Aantal),
            ],
            [WezenEvent] = [("orphaned", true, Aantal), ("threshold", true, Drempel)],
            [GecorrigeerdEvent] =
            [
                ("op", true, n => Woord(n, [.. Bewerkingen, "undo"])), ("type", true, n => n is null || Woord(n, Voorkeurtypen)),
                ("scope", true, n => Woord(n, "item", "variant")), ("propagated", true, Voortgezet),
            ],
            [ReviewEvent] = [("count", true, Aantal), ("reasons", true, Telling)],
        };

    /// <summary>Controleert een payload tegen <see cref="EventVelden"/>; geeft het eerste afwijkende veld of null.</summary>
    internal static string? EventAfwijking(string eventType, JsonObject payload)
    {
        if (!EventVelden.TryGetValue(eventType, out var velden))
        {
            return "event_type";
        }

        foreach (var (naam, _) in payload)
        {
            if (!velden.Any(v => v.Veld == naam))
            {
                return naam;
            }
        }

        return velden.FirstOrDefault(v => payload.TryGetPropertyValue(v.Veld, out var w) ? !v.Geldig(w) : v.Verplicht).Veld;
    }

    /// <summary>Meldt een F6-event via de ene outbox, alleen na de schemacontrole (geen titels, paden of gebruikers).</summary>
    internal void Meld(string eventType, string entityType, string entityId, JsonObject payload, string? gebruiker = null)
    {
        if (EventAfwijking(eventType, payload) is { } veld)
        {
            throw new ArgumentException("F6-event " + eventType + " past niet bij het schema (veld " + veld + ").", nameof(payload));
        }

        // Een gebruikersactie draagt alleen het accountpseudoniem; PrivacyService vervangt het bij UserDeleted.
        if (gebruiker is null)
        {
            _outbox.Meld(Slug, eventType, entityType, entityId, payload);
        }
        else
        {
            _outbox.Meld(Slug, eventType, entityType, entityId, payload, "user", gebruiker);
        }
    }

    /// <summary>De ondoorzichtige ID van een bibliotheek of serie voor de Hub (nooit de server-ID).</summary>
    internal string Opaak(string soort, Guid id) => "o_" + _geheimen.OpaakId("segments-" + soort, Id(id));

    public override IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu) => type switch
    {
        CoverageType => Dekking(nu),
        ReviewType => Review(nu),
        _ => [],
    };

    /// <summary>De redenen voor review per item: heruitlijnen, wees, of een gedetecteerd vak onder de publicatiegrens.</summary>
    internal static IEnumerable<string> Redenen(SegmentItem item)
    {
        if (item.Heruitlijnen)
        {
            yield return "realign_needed";
        }

        if (item.Wees)
        {
            yield return "orphan";
        }

        if (!item.Bevestigd && item.Kandidaten.Any(k => k.Bron == "detected" && !k.Publiceerbaar))
        {
            yield return "low_confidence";
        }
    }

    private List<JsonObject> Dekking(DateTimeOffset nu)
    {
        var dienst = _diensten?.GetService<SegmentDienst>();
        var lijst = new List<JsonObject>();
        foreach (var bib in Bibliotheken().Where(BibliotheekAan))
        {
            var items = Selectie(bib).Where(i => !i.Wees).ToList();
            int Met(MediaSegmentType type) => items.Count(i => i.Kandidaten.Any(k => k.Type == type));
            var achterstand = dienst?.Achterstand(bib);
            var laatste = dienst?.LaatsteRun(bib);
            var id = Opaak("library", bib);
            lijst.Add(new JsonObject
            {
                ["id"] = id,
                ["observed_at"] = Core.Outbox.Outbox.Iso(nu),
                ["library_id"] = id,
                ["episodes"] = items.Count,
                ["with_intro"] = Met(MediaSegmentType.Intro),
                ["with_outro"] = Met(MediaSegmentType.Outro),
                ["with_recap"] = Met(MediaSegmentType.Recap),
                ["review_open"] = Selectie(bib).Count(i => Redenen(i).Any()),
                ["backlog"] = achterstand,
                ["backlog_estimate_days"] = achterstand is int n ? dienst!.SchattingDagen(n) : null,
                ["backlog_estimate_kind"] = "schatting",
                ["publication"] = Modus(bib, null),
                ["last_run_utc"] = laatste is DateTimeOffset t ? Core.Outbox.Outbox.Iso(t) : null,
            });
        }

        return lijst;
    }

    private List<JsonObject> Review(DateTimeOffset nu)
    {
        var lijst = new List<JsonObject>();
        foreach (var bib in Bibliotheken().Where(BibliotheekAan))
        {
            // Per serie; films (zonder serie) samen per bibliotheek.
            foreach (var groep in Selectie(bib).GroupBy(i => i.Serie).OrderBy(g => g.Key))
            {
                var redenen = groep.SelectMany(Redenen).ToList();
                if (redenen.Count == 0)
                {
                    continue;
                }

                var id = groep.Key is Guid serie ? Opaak("series", serie) : Opaak("library", bib);
                var perReden = new JsonObject();
                foreach (var reden in new[] { "realign_needed", "orphan", "low_confidence" })
                {
                    perReden[reden] = redenen.Count(r => r == reden);
                }

                lijst.Add(new JsonObject
                {
                    ["id"] = id,
                    ["observed_at"] = Core.Outbox.Outbox.Iso(nu),
                    ["scope"] = groep.Key.HasValue ? "series" : "library",
                    ["series_id"] = groep.Key.HasValue ? id : null,
                    ["library_id"] = Opaak("library", bib),
                    ["count"] = groep.Count(i => Redenen(i).Any()),
                    ["by_reason"] = perReden,
                });
            }
        }

        return lijst;
    }

    // Een geheel getal vanaf 0, ongeacht het .NET-type achter de waarde (int of long).
    private static bool Aantal(JsonNode? n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.Number
        && long.TryParse(v.ToJsonString(), NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private static bool Woord(JsonNode? n, params string[] woorden) => n is JsonValue v && v.TryGetValue<string>(out var w) && woorden.Contains(w);

    private static bool Gepubliceerd(JsonNode? n) => n is JsonObject o && o.Count == 4
        && new[] { "intro", "outro", "recap", "preview" }.All(k => o.TryGetPropertyValue(k, out var w) && Aantal(w));

    private static bool Voortgezet(JsonNode? n) => n is JsonObject o && o.Count == 2
        && o.TryGetPropertyValue("proposed", out var p) && Aantal(p) && o.TryGetPropertyValue("applied", out var a) && Aantal(a);

    private static bool Telling(JsonNode? n) => n is JsonObject o && o.Count is > 0 and <= 4
        && o.All(r => r.Key is "report" or "realign_needed" or "orphan" or "low_confidence" && Aantal(r.Value));

    private static bool Drempel(JsonNode? n) => n is JsonObject o && o.Count == 2
        && o.TryGetPropertyValue("percent", out var p) && Aantal(p) && o.TryGetPropertyValue("items", out var i) && Aantal(i);
}
