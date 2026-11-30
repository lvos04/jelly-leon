using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>Eén render-node zoals de container hem ziet. De identiteit is het PCI-slot, het pad is het renderD-apparaat.</summary>
internal sealed record GpuApparaat(string PciSlot, string RenderNode, string Vendor, string Device, string Driver);

/// <summary>
/// F5-S3 (B03-062, BOUWPLAN F5.3.4): leest de render-nodes uit sysfs (alleen lezen) en bepaalt de topologie uit de door
/// de beheerder bevestigde rollen (D08). De assistent vult nooit zelf een rol of waarde voor de NAS in: zonder bevestiging
/// is de topologie <c>unknown</c> (of <c>none</c> als er geen node is).
/// </summary>
internal static class GpuDetectie
{
    public static readonly string[] Rollen = ["uhd770_class", "a310_class", "other", "disabled"];

    /// <summary>De render-nodes onder <paramref name="drm"/> waarvan het apparaat in <paramref name="dev"/> bestaat.</summary>
    public static IReadOnlyList<GpuApparaat> Lees(string drm = "/sys/class/drm", string dev = "/dev/dri")
    {
        if (!Directory.Exists(drm))
        {
            return [];
        }

        var nodes = new List<GpuApparaat>();
        foreach (var map in Directory.EnumerateDirectories(drm, "renderD*").Order(StringComparer.Ordinal))
        {
            var naam = Path.GetFileName(map);
            var uevent = Path.Combine(map, "device", "uevent");
            // Het pad zoals de server het aan ffmpeg geeft; dev is alleen voor de bestaanscontrole (tests: nagebootste map).
            var pad = "/dev/dri/" + naam;
            if (!File.Exists(uevent) || !File.Exists(Path.Combine(dev, naam)))
            {
                continue;
            }

            var velden = File.ReadAllLines(uevent)
                .Select(r => r.Split('=', 2))
                .Where(d => d.Length == 2)
                .GroupBy(d => d[0], StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.First()[1].Trim(), StringComparer.Ordinal);
            var id = velden.GetValueOrDefault("PCI_ID", string.Empty).Split(':');
            var slot = velden.GetValueOrDefault("PCI_SLOT_NAME", string.Empty);
            if (slot.Length == 0 || slot.Length > 32 || id.Length != 2)
            {
                continue;
            }

            nodes.Add(new GpuApparaat(slot, pad, id[0].ToLowerInvariant(), id[1].ToLowerInvariant(), velden.GetValueOrDefault("DRIVER", "onbekend")));
        }

        return nodes;
    }

    /// <summary>De topologie uit de zichtbare nodes en de bevestigde rollen (alleen rollen waarvan slot en pad nog kloppen).</summary>
    public static string Topologie(int zichtbaar, IReadOnlyCollection<string> bevestigdeRollen)
    {
        if (zichtbaar == 0)
        {
            return "none";
        }

        int a = bevestigdeRollen.Count(r => r == "a310_class"), u = bevestigdeRollen.Count(r => r == "uhd770_class"), o = bevestigdeRollen.Count(r => r == "other");
        return (a, u, o) switch
        {
            (1, 1, 0) => "two_gpu",
            (1, 0, 0) => "a310_only",
            (0, 1, 0) => "uhd770_only",
            (0, 0, 1) => "single_other",
            _ => "unknown",
        };
    }

    /// <summary>De klasse is een voorstel uit de meting: AV1-encode gehaald = dg2_like, anders adl_like; geen Intel = other.</summary>
    public static string Klasse(GpuApparaat node, int? av1Max) => node.Vendor != "8086" ? "other" : av1Max switch
    {
        null => "unknown",
        > 0 => "dg2_like",
        _ => "adl_like",
    };
}
