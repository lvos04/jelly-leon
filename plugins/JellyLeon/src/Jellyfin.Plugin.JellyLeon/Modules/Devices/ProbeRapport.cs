using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Http;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// Strikte schemacontrole van het proberapport (F5.5.2 <c>ProbeReport</c>). Ook geneste objecten weigeren onbekende velden:
/// alleen media-capabilities en schermkenmerken, geen fingerprinting (F5.4.4). Een fout geeft 422 <c>validation_error</c>.
/// </summary>
internal static class ProbeRapport
{
    public const int MaxResultaten = 200;

    private static readonly string[] _lagen = ["modern", "legacy", "tv", "desktop", "mobile"];
    private static readonly string[] _soorten = ["media-source", "file"];
    private static readonly string[] _hdr = ["smpteSt2086", "smpteSt2094-10", "smpteSt2094-40"];
    private static readonly string[] _gamut = ["srgb", "p3", "rec2020"];
    private static readonly string[] _transfer = ["srgb", "pq", "hlg"];
    private static readonly string[] _methoden = ["mediaCapabilities", "canPlayType", "isTypeSupported", "MediaCodecList", "AudioCapabilities"];

    /// <summary>Controleert de body; gooit 422 bij de eerste ongeldige laag.</summary>
    public static void Controleer(JsonObject? body)
    {
        var l = new BodyLezer(body);
        l.Tekst("suite_version", true, 32);
        Object(l, "client", false, c =>
        {
            c.Tekst("name", false, 64);
            c.Tekst("version", false, 64);
            Keuze(c, "role", ClientRol.Alle);
            Keuze(c, "layout", _lagen);
        });
        var resultaten = l.Node("results", true);
        if (resultaten is not null && (resultaten is not JsonArray lijst || lijst.Count > MaxResultaten))
        {
            l.Fout("results", "type", $"Verwacht een lijst van hooguit {MaxResultaten} resultaten.");
        }
        else if (resultaten is JsonArray rijen)
        {
            foreach (var rij in rijen)
            {
                Object(rij, "results[]", r =>
                {
                    Object(r, "config", true, c =>
                    {
                        Keuze(c, "type", _soorten);
                        c.Tekst("content_type", false, 256);
                        c.Geheel("width", false, 0, 16384);
                        c.Geheel("height", false, 0, 16384);
                        Getal(c, "framerate", 0, 1000);
                        c.Geheel("bitrate", false, 0, int.MaxValue);
                        Keuze(c, "hdr_metadata_type", _hdr);
                        Keuze(c, "color_gamut", _gamut);
                        Keuze(c, "transfer_function", _transfer);
                        c.Tekst("channels", false, 16);
                        c.Bool("spatial_rendering", false);
                    });
                    r.Bool("supported", true);
                    r.Bool("smooth", false);
                    r.Bool("power_efficient", false);
                    if (r.Node("method", true) is not null)
                    {
                        Keuze(r, "method", _methoden);
                    }
                });
            }
        }

        Object(l, "display", false, d =>
        {
            d.Bool("dynamic_range_high", false);
            d.Bool("video_dynamic_range_high", false);
            Keuze(d, "color_gamut", _gamut);
            d.Geheel("width_px", false, 0, 65535);
            d.Geheel("height_px", false, 0, 65535);
        });
        Object(l, "audio", false, a =>
        {
            a.Geheel("max_channel_count", false, 0, 64);
            if (a.Node("passthrough", false) is { } door
                && (door is not JsonArray codecs || codecs.Count > 32 || codecs.Any(x => x?.GetValueKind() != JsonValueKind.String || x.GetValue<string>().Length is 0 or > 32)))
            {
                a.Fout("passthrough", "type", "Verwacht een lijst van hooguit 32 codecnamen.");
            }
        });
        Object(l, "subtitles", false, s =>
        {
            s.Bool("canvas2d", false);
            s.Bool("libass", false);
        });
        var gemeten = l.Tekst("measured_at", true, 40);
        if (gemeten is not null && (!gemeten.Contains('T', StringComparison.Ordinal)
            || !DateTimeOffset.TryParse(gemeten, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _)))
        {
            l.Fout("measured_at", "formaat", "Verwacht een ISO-8601-tijd.");
        }

        l.Klaar();
    }

    private static void Object(BodyLezer ouder, string naam, bool verplicht, Action<BodyLezer> velden)
    {
        var node = ouder.Node(naam, verplicht);
        if (node is not null)
        {
            Object(node, naam, velden, ouder);
        }
    }

    private static void Object(JsonNode? node, string naam, Action<BodyLezer> velden, BodyLezer? ouder = null)
    {
        if (node is not JsonObject obj)
        {
            if (ouder is null)
            {
                throw Core.Errors.Fouten.Validatie((naam, "type", "Verwacht een object."));
            }

            ouder.Fout(naam, "type", "Verwacht een object.");
            return;
        }

        var lezer = new BodyLezer(obj);
        velden(lezer);
        lezer.Klaar();
    }

    private static void Keuze(BodyLezer l, string naam, string[] toegestaan)
    {
        var waarde = l.Tekst(naam, false, 32);
        if (waarde is not null && !toegestaan.Contains(waarde, StringComparer.Ordinal))
        {
            l.Fout(naam, "enum", "Kies uit " + string.Join(", ", toegestaan) + ".");
        }
    }

    private static void Getal(BodyLezer l, string naam, double min, double max)
    {
        var node = l.Node(naam, false);
        if (node is not null && (node.GetValueKind() != JsonValueKind.Number || !node.AsValue().TryGetValue<double>(out var getal) || getal < min || getal > max))
        {
            l.Fout(naam, "bereik", $"Verwacht een getal van {min} tot {max}.");
        }
    }
}
