using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations;

/// <summary>Exports en de bewaartermijn van kopieën met persoonsgegevens (F2.4.3, F2.4.4).</summary>
internal sealed partial class RecommendationsModule
{
    internal const int MaxKopieen = 3;
    internal static readonly TimeSpan Bewaartermijn = TimeSpan.FromDays(30);
    private const string ExportVoorvoegsel = "recommendations-export-";

    /// <summary>
    /// Een consistente kopie van de eigen database in <c>backups/</c>, zonder <c>rec_interaction</c> en <c>rec_household</c>, met een
    /// manifest (sha256, aantallen). Bevat geen geheimen: F2 heeft er geen. Herstel: module uit, bestand terugzetten.
    /// </summary>
    internal JsonObject MaakExport(DateTimeOffset nu)
    {
        RuimOp(nu, alles: false);
        var naam = ExportVoorvoegsel + Stempel(nu) + "-" + Guid.NewGuid().ToString("N")[..8] + ".db";
        var pad = Path.Combine(BackupDir, naam);
        var (sha256, aantallen) = Db.MaakKopieZonder(pad, ["rec_interaction", "rec_household"]);
        var manifest = new JsonObject
        {
            ["created_at"] = Core.Outbox.Outbox.Iso(nu),
            ["expires_at"] = Core.Outbox.Outbox.Iso(nu + Bewaartermijn),
            ["module"] = ModuleSlug,
            ["schema_version"] = SchemaVersie,
            ["file"] = naam,
            ["sha256"] = sha256,
            ["include_interactions"] = false,
            ["counts"] = aantallen,
        };
        _bestanden.SchrijfAtomisch(pad + ".json", Encoding.UTF8.GetBytes(manifest.ToJsonString()));
        Meld(ExportedEvent, new JsonObject { ["export_id"] = Path.GetFileNameWithoutExtension(naam), ["bytes"] = new FileInfo(pad).Length, ["sha256"] = sha256 });
        return manifest;
    }

    /// <summary>De exports in <c>backups/</c> (alleen de eigen namen).</summary>
    internal IReadOnlyList<string> Exports() => Directory.Exists(BackupDir)
        ? Directory.EnumerateFiles(BackupDir, ExportVoorvoegsel + "*.db").Order(StringComparer.Ordinal).ToList()
        : [];

    /// <summary>
    /// Bewaartermijn: hooguit <see cref="MaxKopieen"/> pre-migratiekopieën en kopieën en exports hooguit 30 dagen
    /// (op de stempel in de naam). Met <paramref name="alles"/> ("Alle kopieën nu wissen") verdwijnen ze allemaal.
    /// Raakt alleen eigen db-kopieën, nooit media of andere bestanden.
    /// </summary>
    internal JsonObject RuimOp(DateTimeOffset nu, bool alles)
    {
        var kopieen = 0;
        var lijst = Db.Kopieen();
        for (var i = 0; i < lijst.Count; i++)
        {
            if (alles || i >= MaxKopieen || TeOud(Path.GetFileName(lijst[i]).Split('.')[^2], nu))
            {
                Db.VerwijderKopie(lijst[i]);
                kopieen++;
            }
        }

        var exports = 0;
        foreach (var export in Exports())
        {
            var stempel = Path.GetFileName(export)[ExportVoorvoegsel.Length..];
            if (alles || TeOud(stempel.Length >= 14 ? stempel[..14] : string.Empty, nu))
            {
                foreach (var bestand in new[] { export, export + ".json" }.Where(File.Exists))
                {
                    _bestanden.Verwijder(bestand);
                }

                exports++;
            }
        }

        return new JsonObject { ["copies"] = kopieen, ["exports"] = exports };
    }

    // Een onleesbare stempel telt als verlopen: zo'n kopie kan nooit eeuwig blijven staan.
    private static bool TeOud(string stempel, DateTimeOffset nu) =>
        !DateTime.TryParseExact(stempel, "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var gemaakt)
        || nu.UtcDateTime - gemaakt > Bewaartermijn;
}
