using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>Alleen de constante die VertaalKwaliteit nodig heeft; de waarde is gelijk aan die in SubtitlesModule.Vertaling.cs (test_jlt21 bewaakt dat).</summary>
internal sealed partial class SubtitlesModule
{
    public const string Herkomst = "machinevertaling";
}

/// <summary>
/// Meetconsole voor JLT-21: <c>plan</c> (segmenten voor de motor), <c>bouw</c> (vertaalde SRT uit de motorantwoorden) en <c>beoordeel</c>
/// (score en besluit per document). Alleen bestanden in en uit; praat zelf niet met de motor.
/// </summary>
internal static class Program
{
    private static readonly UTF8Encoding Utf8 = new(false, false);

    private static int Main(string[] args)
    {
        switch (args)
        {
            case ["plan", var bron, var uit]:
                {
                    var plan = VertaalPijplijn.Plan(Lees(bron));
                    var segmenten = new JsonArray([.. plan.Segmenten.Select(s => (JsonNode)new JsonObject
                    {
                        ["id"] = s.Id,
                        ["text"] = s.Tekst,
                        ["cues"] = new JsonArray([.. s.Plaatsen.Select(p => (JsonNode)p.Cue).Distinct()]),
                    })]);
                    File.WriteAllText(uit, new JsonObject { ["versie"] = VertaalPijplijn.Versie, ["cues"] = plan.Cues.Count, ["segmenten"] = segmenten }.ToJsonString(), Utf8);
                    return 0;
                }

            case ["bouw", var bron, var vertaald, var uit]:
                {
                    var plan = VertaalPijplijn.Plan(Lees(bron));
                    var kaart = JsonNode.Parse(File.ReadAllText(vertaald, Utf8))!.AsObject().ToDictionary(p => p.Key, p => p.Value!.GetValue<string>(), StringComparer.Ordinal);
                    if (VertaalPijplijn.Bouw(plan, kaart) is not { } uitvoer)
                    {
                        Console.WriteLine(new JsonObject { ["fout"] = "lege_of_ontbrekende_vertaling" }.ToJsonString());
                        return 2;
                    }

                    File.WriteAllText(uit, uitvoer.Srt, Utf8);
                    Console.WriteLine(new JsonObject { ["cues"] = uitvoer.Cues, ["te_lang"] = uitvoer.TeLang }.ToJsonString());
                    return 0;
                }

            case ["beoordeel", var lijst, var uit, var min, var afkeur]:
                {
                    var ondergrens = double.Parse(min, System.Globalization.CultureInfo.InvariantCulture);
                    var afkeurgrens = double.Parse(afkeur, System.Globalization.CultureInfo.InvariantCulture);
                    // "Boven de drempel" = wat de plugin zou publiceren als AutoPublish aan stond met een kalibratie die het toestaat.
                    var toegestaan = new Kalibratie("meting", true);
                    var resultaten = new JsonArray();
                    foreach (var item in JsonNode.Parse(File.ReadAllText(lijst, Utf8))!.AsArray())
                    {
                        var kwaliteit = VertaalKwaliteit.Beoordeel(Lees(item!["bron"]!.GetValue<string>()), Lees(item["doel"]!.GetValue<string>()), SubtitlesModule.Herkomst);
                        var (status, reden) = VertaalKwaliteit.Beslis(kwaliteit, ondergrens, afkeurgrens, autoPublish: true, toegestaan);
                        var json = kwaliteit.Json();
                        json["id"] = item["id"]!.GetValue<string>();
                        json["status"] = status;
                        json["reden"] = reden;
                        resultaten.Add(json);
                    }

                    File.WriteAllText(uit, resultaten.ToJsonString(), Utf8);
                    return 0;
                }

            default:
                Console.Error.WriteLine("gebruik: plan <bron.srt> <uit.json> | bouw <bron.srt> <vertaald.json> <uit.srt> | beoordeel <lijst.json> <uit.json> <min> <afkeur>");
                return 64;
        }
    }

    // Een leeg of cueloos bestand is een lege lijst (de kwaliteitscontrole geeft dan structuurfout).
    private static List<SrtCue> Lees(string pad) => [.. VertaalPijplijn.Lees(File.ReadAllText(pad, Utf8)) ?? []];
}
