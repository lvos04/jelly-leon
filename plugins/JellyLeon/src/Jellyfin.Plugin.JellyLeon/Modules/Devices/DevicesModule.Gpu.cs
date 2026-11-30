using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Jellyfin.Plugin.JellyLeon.Core.Storage;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>Bevestigde node (D08-testbevestiging), gemeten capaciteit en een back-up van <c>encoding.xml</c>.</summary>
internal sealed record GpuToewijzing(string PciSlot, string RenderNode, string Rol, DateTimeOffset BevestigdOp);

/// <summary>Eén gemeten (of met MediaGuard-last gemeten) werkklasse op een node.</summary>
internal sealed record GpuCapaciteit(string PciSlot, string Werkklasse, int MaxConcurrent, double? Fps, double? CpuKernen, string Bron, DateTimeOffset GemetenOp);

/// <summary>F5-S3 (B03-062): opslag van de assistent in <c>devices.db</c>. Geen persoonsgegevens; alleen hardware en instellingen.</summary>
internal sealed partial class DevicesModule
{
    // Toevoegend (migratie 3): bestaande tabellen blijven ongewijzigd.
    private const string Migratie3 =
        "CREATE TABLE gpu_mapping(pci_slot TEXT PRIMARY KEY, render_node TEXT NOT NULL, rol TEXT NOT NULL, bevestigd INTEGER NOT NULL);"
        + "CREATE TABLE gpu_capacity(pci_slot TEXT NOT NULL, werkklasse TEXT NOT NULL, max_concurrent INTEGER NOT NULL, fps REAL, cpu_kernen REAL, "
        + "bron TEXT NOT NULL, gemeten INTEGER NOT NULL, PRIMARY KEY(pci_slot, werkklasse));"
        + "CREATE TABLE encoding_backup(id TEXT PRIMARY KEY, gemaakt INTEGER NOT NULL, sha256 TEXT NOT NULL, xml BLOB NOT NULL);";

    public IReadOnlyList<GpuToewijzing> GpuToewijzingen() => Db.Met(v => JlDatabase.Rijen(v, "SELECT pci_slot, render_node, rol, bevestigd FROM gpu_mapping ORDER BY pci_slot")
        .Select(r => new GpuToewijzing((string)r[0]!, (string)r[1]!, (string)r[2]!, DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[3], CultureInfo.InvariantCulture))))
        .ToList());

    /// <summary>Vervangt de hele toewijzing (één bevestiging van de beheerder) en wist de metingen van nodes die verdwijnen.</summary>
    public void ZetGpuToewijzingen(IReadOnlyList<GpuToewijzing> toewijzingen) => Db.Met(v =>
    {
        JlDatabase.Voer(v, "DELETE FROM gpu_mapping");
        foreach (var t in toewijzingen)
        {
            JlDatabase.Voer(v, "INSERT INTO gpu_mapping(pci_slot, render_node, rol, bevestigd) VALUES($s, $r, $o, $b)",
                ("$s", t.PciSlot), ("$r", t.RenderNode), ("$o", t.Rol), ("$b", t.BevestigdOp.ToUnixTimeSeconds()));
        }

        return JlDatabase.Voer(v, "DELETE FROM gpu_capacity WHERE pci_slot NOT IN (SELECT pci_slot FROM gpu_mapping)");
    });

    public IReadOnlyList<GpuCapaciteit> GpuCapaciteiten() => Db.Met(v => JlDatabase.Rijen(v, "SELECT pci_slot, werkklasse, max_concurrent, fps, cpu_kernen, bron, gemeten FROM gpu_capacity ORDER BY pci_slot, werkklasse")
        .Select(r => new GpuCapaciteit((string)r[0]!, (string)r[1]!, Convert.ToInt32(r[2], CultureInfo.InvariantCulture),
            r[3] is null ? null : Convert.ToDouble(r[3], CultureInfo.InvariantCulture), r[4] is null ? null : Convert.ToDouble(r[4], CultureInfo.InvariantCulture),
            (string)r[5]!, DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[6], CultureInfo.InvariantCulture))))
        .ToList());

    public void ZetGpuCapaciteit(GpuCapaciteit c) => Db.Met(v => JlDatabase.Voer(v,
        "INSERT OR REPLACE INTO gpu_capacity(pci_slot, werkklasse, max_concurrent, fps, cpu_kernen, bron, gemeten) VALUES($s, $w, $m, $f, $c, $b, $g)",
        ("$s", c.PciSlot), ("$w", c.Werkklasse), ("$m", c.MaxConcurrent), ("$f", c.Fps), ("$c", c.CpuKernen), ("$b", c.Bron), ("$g", c.GemetenOp.ToUnixTimeSeconds())));

    public void BewaarEncodingBackup(string id, byte[] xml, string sha256, DateTimeOffset nu) => Db.Met(v => JlDatabase.Voer(v,
        "INSERT INTO encoding_backup(id, gemaakt, sha256, xml) VALUES($i, $g, $s, $x)", ("$i", id), ("$g", nu.ToUnixTimeSeconds()), ("$s", sha256), ("$x", xml)));

    public byte[]? EncodingBackup(string id) => Db.Met(v => JlDatabase.Scalar(v, "SELECT xml FROM encoding_backup WHERE id = $i", ("$i", id)) as byte[]);
}
