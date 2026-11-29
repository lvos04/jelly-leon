using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jellyfin.Plugin.JellyLeon.Modules.Segments.Audio;

/// <summary>Zet de audiokenmerken van de bestandspas (<c>Core.Kenmerken.Bestandskenmerken</c>, afnemer F6) om in engine-invoer.</summary>
internal static class AudioInvoer
{
    /// <summary>Null zonder bruikbare gewone afdruk. Een onleesbare variant of stilte telt niet mee; de cache is weggooibaar.</summary>
    public static AudioAflevering? Lees(Guid id, int seizoen, int aflevering, double duur, JsonObject? kenmerken)
    {
        if (kenmerken?["audio"] is not JsonObject audio || !double.IsFinite(duur) || duur <= 0)
        {
            return null;
        }

        var gewoon = Chromaprint.Decodeer(Tekst(audio["chromaprint"]));
        if (gewoon.Length == 0)
        {
            return null;
        }

        var afdrukken = new List<Afdruk> { new(gewoon, 1) };
        foreach (var variant in (audio["chromaprint_varianten"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var factor = Getal(variant["factor"]);
            var waarden = Chromaprint.Decodeer(Tekst(variant["chromaprint"]));
            if (factor is > .5 and < 2 && waarden.Length > 0)
            {
                afdrukken.Add(new Afdruk(waarden, factor.Value));
            }
        }

        var stilte = new List<(double, double)>();
        foreach (var vak in (audio["stilte"] as JsonArray ?? []).OfType<JsonArray>().Where(v => v.Count == 2))
        {
            if (Getal(vak[0]) is { } van && (vak[1] is null ? duur : Getal(vak[1])) is { } tot && van < tot)
            {
                stilte.Add((van, tot));
            }
        }

        return new AudioAflevering(id, seizoen, aflevering, duur, afdrukken, stilte);
    }

    private static string? Tekst(JsonNode? knoop) => knoop?.GetValueKind() == JsonValueKind.String ? knoop.GetValue<string>() : null;

    private static double? Getal(JsonNode? knoop) =>
        knoop?.GetValueKind() == JsonValueKind.Number && knoop.GetValue<double>() is var d && double.IsFinite(d) ? d : null;
}
