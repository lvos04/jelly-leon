using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Modules.Quality;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;

/// <summary>
/// Recall-harnas (S-G3-12): zet de ruwe werkerfeiten van <c>b03h qc-recall feiten</c> om in oordelen met dezelfde Detectie als
/// de plugin. Zonder JL_QC_FEITEN draait alleen de vorm op een fixture; met JL_QC_FEITEN (map met de JSON per bestand) en
/// JL_QC_OORDELEN (uitvoerpad) schrijft hij de oordelen die <c>b03h qc-recall tel</c> telt.
/// </summary>
public sealed class KwaliteitRecallTests
{
    [Fact]
    public void Oordeel_geeft_per_niveau_de_bevindingen_met_bereiken()
    {
        var brok = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Quality-Fixtures", "v2-beschadigd-midden.json")))!.AsObject();
        var feit = new JsonObject
        {
            ["id"] = "t-qc/x.mkv",
            ["niveau_1_5"] = new JsonObject { ["fout"] = "media_read_failed" },
            ["niveau_2"] = new JsonArray(new JsonObject { ["klaar"] = brok }),
        };

        var oordeel = Oordeel(feit);

        Assert.Equal("onbekend", oordeel["1.5"]![0]!["ernst"]!.GetValue<string>());
        var fout = oordeel["2"]!.AsArray().First(b => b!["type"]!.GetValue<string>() == "decode_error")!;
        Assert.Equal("hoog", fout["ernst"]!.GetValue<string>());
        Assert.InRange(fout["bereiken"]![0]![0]!.GetValue<double>(), 31.5, 33.9);
    }

    [Fact]
    public void Schrijft_oordelen_als_de_feitenmap_is_opgegeven()
    {
        var map = Environment.GetEnvironmentVariable("JL_QC_FEITEN");
        var uit = Environment.GetEnvironmentVariable("JL_QC_OORDELEN");
        if (string.IsNullOrEmpty(map) || string.IsNullOrEmpty(uit))
        {
            return; // alleen in de recall-run (harnas-README, qc-recall)
        }

        var alles = new JsonObject();
        foreach (var bestand in Directory.GetFiles(map, "*.json").Order(StringComparer.Ordinal))
        {
            var feit = JsonNode.Parse(File.ReadAllText(bestand))!.AsObject();
            alles[feit["id"]!.GetValue<string>()] = Oordeel(feit);
        }

        File.WriteAllText(uit, alles.ToJsonString());
        Assert.NotEmpty(alles);
    }

    private static JsonObject Oordeel(JsonObject feit)
    {
        var n15 = feit["niveau_1_5"]!.AsObject();
        var brokken = feit["niveau_2"]!.AsArray().Select(b => b!.AsObject()).ToList();
        IReadOnlyList<Bevinding> Twee()
        {
            if (brokken.FirstOrDefault(b => b["klaar"] is null) is { } fout)
            {
                return [Detectie.Niet(fout["fout"]?.GetValue<string>() ?? "worker_failed")];
            }

            var klaar = brokken.Select(b => b["klaar"]!.AsObject()).ToList();
            return Detectie.Niveau2(klaar[^1], [.. klaar.Select(k => k["volledig"]).OfType<JsonObject>()]); // zoals QualityDienst.Volledig
        }

        var probe = (n15["klaar"] ?? brokken.Select(b => b["klaar"]).FirstOrDefault(k => k is not null))?["probe"];
        return new JsonObject
        {
            ["start_s"] = probe?["start_s"]?.GetValue<double>() ?? 0, // de bevindingen staan relatief aan het begin, zoals een speler ze toont
            ["1.5"] = Lijst(() => n15["klaar"] is JsonObject k ? Detectie.Niveau1(k) : [Detectie.Niet(n15["fout"]!.GetValue<string>())]),
            ["2"] = Lijst(Twee),
        };
    }

    private static JsonArray Lijst(Func<IReadOnlyList<Bevinding>> maak)
    {
        IReadOnlyList<Bevinding> bevindingen;
        try
        {
            bevindingen = maak();
        }
        catch (OnbekendVoorvoegselException)
        {
            bevindingen = [Detectie.OnbekendLog()];
        }

        return new JsonArray([.. bevindingen.Select(b => (JsonNode)new JsonObject
        {
            ["type"] = b.Type,
            ["ernst"] = b.Ernst,
            ["categorie"] = b.Categorie,
            ["reden"] = b.Reden,
            ["bereiken"] = new JsonArray([.. b.Bereiken.Select(r => (JsonNode)new JsonArray(r.Van, r.Tot))]),
        })]);
    }
}
