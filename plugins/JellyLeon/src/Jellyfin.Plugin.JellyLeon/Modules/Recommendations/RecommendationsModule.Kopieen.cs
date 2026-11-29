using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Storage;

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
        EisRuimte();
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

    /// <summary>Gets or sets de vrije ruimte in bytes op het volume van een pad (vervangbaar in tests).</summary>
    internal Func<string, long> VrijeRuimte { get; set; } = Schijfruimte.Vrij;

    /// <summary>F2.5.2: een export vraagt minstens twee keer de databasegrootte vrij, anders 503 storage_unavailable (insufficient_space).</summary>
    private void EisRuimte()
    {
        var db = new FileInfo(_paden.ModuleDb(ModuleSlug));
        var wal = new FileInfo(db.FullName + "-wal");
        var nodig = 2 * ((db.Exists ? db.Length : 0) + (wal.Exists ? wal.Length : 0));
        if (VrijeRuimte(BackupDir) < nodig)
        {
            throw Core.Errors.Fouten.RuimteTekort();
        }
    }

    /// <summary>De manifesten van de eigen exports, nieuwste eerst; het pad is relatief aan de modulemap.</summary>
    internal JsonArray ExportLijst() => new(Exports().Reverse().Select(pad =>
    {
        var manifest = LeesManifest(pad);
        return (JsonNode)new JsonObject
        {
            ["export_id"] = Path.GetFileNameWithoutExtension(pad),
            ["path"] = "backups/" + Path.GetFileName(pad),
            ["bytes"] = new FileInfo(pad).Length,
            ["sha256"] = (string?)manifest?["sha256"],
            ["created_at"] = (string?)manifest?["created_at"],
            ["expires_at"] = (string?)manifest?["expires_at"],
        };
    }).ToArray());

    private static JsonObject? LeesManifest(string pad)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllBytes(pad + ".json")) as JsonObject;
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Wist wezen (feedback en onboardingtitels waarvan het item weg is) na een geldige export van hoogstens 24 uur oud;
    /// alleen wezen die al vóór die export wees waren en dus in de export staan. Raakt alleen de eigen database: geen
    /// kijkgeschiedenis, geen Jellyfin- of MediaGuard-gegevens. Bevroren stroomonderbreker: 409 orphan_surge_frozen.
    /// </summary>
    internal int RuimWezenOp(string exportId, DateTimeOffset nu)
    {
        var pad = Exports().FirstOrDefault(e => Path.GetFileNameWithoutExtension(e) == exportId);
        var manifest = pad is null ? null : LeesManifest(pad);
        var gemaakt = DateTimeOffset.TryParse((string?)manifest?["created_at"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var g) ? g : (DateTimeOffset?)null;
        if (pad is null || gemaakt is null || nu - gemaakt > TimeSpan.FromHours(24) || nu < gemaakt
            || (string?)manifest!["sha256"] != Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(pad))))
        {
            throw Core.Errors.Fouten.Conflict("export_required");
        }

        return Db.Transactioneel(v =>
        {
            if (JlDatabase.Scalar(v, "SELECT orphan_surge FROM rec_status WHERE id=1") as long? > 0)
            {
                throw Core.Errors.Fouten.Conflict("orphan_surge_frozen");
            }

            var tot = ("$t", (object?)gemaakt.Value.ToUnixTimeSeconds());
            return JlDatabase.Voer(v, "DELETE FROM rec_feedback WHERE wees_sinds IS NOT NULL AND wees_sinds <= $t", tot)
                + JlDatabase.Voer(v, "DELETE FROM rec_onboarding WHERE wees_sinds IS NOT NULL AND wees_sinds <= $t", tot);
        });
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

        return new JsonObject { ["copies"] = kopieen, ["exports"] = exports, ["deleted"] = kopieen + exports };
    }

    // Een onleesbare stempel telt als verlopen: zo'n kopie kan nooit eeuwig blijven staan.
    private static bool TeOud(string stempel, DateTimeOffset nu) =>
        !DateTime.TryParseExact(stempel, "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var gemaakt)
        || nu.UtcDateTime - gemaakt > Bewaartermijn;
}
