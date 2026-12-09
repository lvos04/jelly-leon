using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using Jellyfin.Plugin.JellyLeon.Core.Storage;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>De stand van één machinevertaling (B03-045): de huidige revisie en de uitkomst van de laatste taak.</summary>
internal sealed record Vertaling(string Id, Guid Item, string Ondertitel, string DoelTaal, string Herkomst, int Revisie, string? Sha256, string? ModelId,
    string? ModelRevisie, string Status, string? Reden, int TeLang)
{
    internal static Vertaling Uit(object?[] r) => new((string)r[0]!, Guid.ParseExact((string)r[1]!, "N"), (string)r[2]!, (string)r[3]!, (string)r[4]!,
        (int)(long)r[5]!, r[6] as string, r[7] as string, r[8] as string, (string)r[9]!, r[10] as string, (int)(long)r[11]!);

    public JsonObject Json() => new()
    {
        ["translation_id"] = Id,
        ["item_id"] = Item.ToString("N"),
        ["target_language"] = DoelTaal,
        ["origin"] = Herkomst,
        ["revision"] = Revisie,
        ["sha256"] = Sha256,
        ["model_id"] = ModelId,
        ["model_revision"] = ModelRevisie,
        ["status"] = Status,
        ["reason"] = Reden,
        ["too_long_cues"] = TeLang,
    };
}

/// <summary>
/// Taaktype <c>subtitle.translate</c> (S-P5-104, B03-045): standaard uit (vertalen staat uit tot de beheerder het aanzet en de motor
/// beschikbaar is). De planner kiest het moment (vensters, rustbudget, pauze bij een kijksessie); de module voert de taak zelf uit
/// (<see cref="IBatchUitkomst.VoerZelfUitAsync"/>), omdat het geheim van de motor nooit naar de werker mag (ADR-0053). De bron wordt
/// alleen gelezen; de vertaalde SRT komt in de eigen opslag (<c>vertalingen/&lt;id&gt;/rNNN.srt</c>) met herkomst <c>machinevertaling</c>.
/// Idempotent op de sha256 van de bron, het model en de pijplijnversie. Er wordt niets gepubliceerd (dat is S-P5-105).
/// </summary>
internal sealed partial class SubtitlesModule
{
    /// <summary>Het taaktype van de machinevertaling.</summary>
    public const string VertaalJob = "subtitle.translate";

    public const string Herkomst = "machinevertaling";

    private const int MaxBron = 4 * 1024 * 1024;

    // S-P5-104: additief. vertaalgeheugen is in deze stap alleen de leeskant (een lege tabel is een geldige toestand; vullen is S-P5-106).
    private const string VertalingSchema = """
        CREATE TABLE vertaling(id TEXT PRIMARY KEY, item TEXT NOT NULL, ondertitel TEXT NOT NULL, bron_sha256 TEXT, doel_taal TEXT NOT NULL,
            herkomst TEXT NOT NULL DEFAULT 'machinevertaling', revisie INTEGER NOT NULL DEFAULT 0, sha256 TEXT, model_id TEXT, model_revisie TEXT,
            sleutel TEXT, status TEXT NOT NULL, reden TEXT, te_lang INTEGER NOT NULL DEFAULT 0, gewijzigd INTEGER NOT NULL);
        CREATE INDEX vertaling_item ON vertaling(item);
        CREATE TABLE vertaling_revisie(id TEXT NOT NULL, revisie INTEGER NOT NULL, sha256 TEXT NOT NULL, bytes INTEGER NOT NULL, sleutel TEXT NOT NULL,
            gemaakt INTEGER NOT NULL, PRIMARY KEY(id, revisie));
        CREATE TABLE vertaalgeheugen(sleutel TEXT PRIMARY KEY, doel TEXT NOT NULL);
        """;

    private const string VertalingKolommen = "id, item, ondertitel, doel_taal, herkomst, revisie, sha256, model_id, model_revisie, status, reden, te_lang";

    private readonly IMtVertaalClient? _vertaler;
    private readonly TimeProvider _klok = TimeProvider.System;

    /// <summary>Initializes a new instance of the <see cref="SubtitlesModule"/> class met de vertaalmotor (S-P5-104).</summary>
    public SubtitlesModule(JlPaths paden, Core.Secrets.SecretStore geheimen, IMtVertaalClient vertaler, TimeProvider klok)
        : this(paden, geheimen)
    {
        _vertaler = vertaler;
        _klok = klok;
    }

    /// <summary>Gets de map met de machinevertalingen (eigen opslag, nooit in een mediamap).</summary>
    internal string VertaalMap => Path.Combine(_paden.ModuleDir(ModuleSlug), "vertalingen");

    internal static string VertalingId(string ondertitel) => CacheSleutel("vertaling\n" + ondertitel)[..32];

    internal string VertalingPad(string id, int revisie) => Path.Combine(VertaalMap, id, string.Create(CultureInfo.InvariantCulture, $"r{revisie:D3}.srt"));

    public Vertaling? VertalingVan(string id) => Db.Met(v => JlDatabase.Rijen(v, $"SELECT {VertalingKolommen} FROM vertaling WHERE id = $i", ("$i", id))
        .Select(Vertaling.Uit).FirstOrDefault());

    public IReadOnlyList<Vertaling> Vertalingen(Guid item) => Db.Met(v => JlDatabase.Rijen(v, $"SELECT {VertalingKolommen} FROM vertaling WHERE item = $i ORDER BY id",
        ("$i", item.ToString("N"))).Select(Vertaling.Uit).ToList());

    /// <summary>Zet een vertaling klaar (status <c>ingepland</c>); een bestaande revisie blijft staan. Geeft het ID.</summary>
    public string PlanVertaling(Guid item, string ondertitel, string doelTaal)
    {
        var id = VertalingId(ondertitel);
        var nu = _klok.GetUtcNow().ToUnixTimeSeconds();
        Db.Met(v => JlDatabase.Voer(v, "INSERT INTO vertaling(id, item, ondertitel, doel_taal, status, gewijzigd) VALUES($i, $it, $o, $d, 'ingepland', $t) "
            + "ON CONFLICT(id) DO UPDATE SET item = $it, doel_taal = $d, status = 'ingepland', reden = NULL, gewijzigd = $t",
            ("$i", id), ("$it", item.ToString("N")), ("$o", ondertitel), ("$d", doelTaal), ("$t", nu)));
        return id;
    }

    /// <summary>De inhoud van de huidige revisie, of null als die er niet is of de sha256 niet klopt.</summary>
    public byte[]? VertaalInhoud(Vertaling vertaling)
    {
        ArgumentNullException.ThrowIfNull(vertaling);
        if (vertaling.Revisie == 0 || vertaling.Sha256 is null)
        {
            return null;
        }

        try
        {
            var inhoud = File.ReadAllBytes(VertalingPad(vertaling.Id, vertaling.Revisie));
            return string.Equals(Convert.ToHexStringLower(SHA256.HashData(inhoud)), vertaling.Sha256, StringComparison.Ordinal) ? inhoud : null;
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Alleen <see cref="VertaalJob"/> voert de module zelf uit; al het andere gaat naar de werker.</summary>
    public Task<JsonObject>? VoerZelfUitAsync(BatchTaak taak, CancellationToken annulering)
    {
        ArgumentNullException.ThrowIfNull(taak);
        return taak.JobType == VertaalJob ? VertaalAsync(taak.Bron, annulering) : null;
    }

    /// <summary>
    /// Vertaalt één extern ondertitelbestand. Antwoordt zoals de werker: <c>{klaar: …}</c> of <c>{fout: …}</c> met een vast woord
    /// (<c>engine_unavailable</c>, <c>capability_unavailable</c>, <c>media_read_failed</c>, <c>vertaling_ongeldig</c>). Nooit een gesimuleerd succes.
    /// </summary>
    internal async Task<JsonObject> VertaalAsync(string ondertitel, CancellationToken annulering)
    {
        var id = VertalingId(ondertitel);
        if (VertalingVan(id) is not { } vertaling)
        {
            return Fout(null, "not_found");
        }

        byte[] bron;
        try
        {
            var info = new FileInfo(ondertitel);
            if (!info.Exists || info.Length > MaxBron || info.LinkTarget is not null)
            {
                return Fout(id, "media_read_failed");
            }

            bron = await File.ReadAllBytesAsync(ondertitel, annulering).ConfigureAwait(false); // alleen lezen; de bron blijft onaangeroerd
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            return Fout(id, "media_read_failed");
        }

        if (_vertaler is null)
        {
            return Fout(id, "capability_unavailable", "geen_motor");
        }

        var status = await _vertaler.StatusAsync(annulering).ConfigureAwait(false);
        if (!status.Beschikbaar)
        {
            return Fout(id, status.Stand == "onbereikbaar" ? "engine_unavailable" : "capability_unavailable", status.Reden);
        }

        var bronSha = Convert.ToHexStringLower(SHA256.HashData(bron));
        var sleutel = string.Join('\n', bronSha, status.ModelId, status.Revisie, VertaalPijplijn.Versie, vertaling.DoelTaal);
        var huidige = Db.Met(v => JlDatabase.Scalar(v, "SELECT sleutel FROM vertaling_revisie WHERE id = $i AND revisie = $r", ("$i", id), ("$r", vertaling.Revisie)) as string);
        if (huidige == sleutel && VertaalInhoud(vertaling) is not null)
        {
            // Dezelfde bron, hetzelfde model en dezelfde pijplijn: geen nieuwe revisie.
            ZetVertaalStatus(id, "klaar", null);
            return new JsonObject { ["klaar"] = new JsonObject { ["translation_id"] = id, ["revision"] = vertaling.Revisie, ["unchanged"] = true } };
        }

        if (VertaalPijplijn.Lees(new UTF8Encoding(false, false).GetString(bron)) is not { } cues)
        {
            return Fout(id, "vertaling_ongeldig", "geen_cues");
        }

        var plan = VertaalPijplijn.Plan(cues);
        var vertaald = new Dictionary<string, string>(StringComparer.Ordinal);
        var open = new List<MtSegment>();
        foreach (var segment in plan.Segmenten)
        {
            if (UitGeheugen(VertaalPijplijn.GeheugenSleutel(segment.Tekst, vertaling.DoelTaal)) is { } bekend)
            {
                vertaald[segment.Id] = bekend;
            }
            else
            {
                open.Add(new MtSegment(segment.Id, segment.Tekst));
            }
        }

        if (open.Count > 0)
        {
            var uitkomst = await _vertaler.VertaalAsync(open, "en", vertaling.DoelTaal, annulering).ConfigureAwait(false);
            if (uitkomst.Segmenten is null)
            {
                return Fout(id, uitkomst.Fout ?? "engine_unavailable", uitkomst.Status.Reden);
            }

            foreach (var segment in uitkomst.Segmenten)
            {
                vertaald[segment.Id] = segment.Tekst;
            }
        }

        if (VertaalPijplijn.Bouw(plan, vertaald) is not { } uitvoer)
        {
            return Fout(id, "vertaling_ongeldig", "lege_of_ontbrekende_vertaling");
        }

        var inhoud = Encoding.UTF8.GetBytes(uitvoer.Srt);
        var sha = Convert.ToHexStringLower(SHA256.HashData(inhoud));
        var nu = _klok.GetUtcNow().ToUnixTimeSeconds();
        var revisie = Db.Transactioneel(v =>
        {
            var nieuw = (int)JlDatabase.Getal(v, "SELECT COALESCE(MAX(revisie), 0) FROM vertaling_revisie WHERE id = $i", ("$i", id)) + 1;
            new InternalWriteScope(_paden).SchrijfAtomisch(VertalingPad(id, nieuw), inhoud);
            JlDatabase.Voer(v, "INSERT INTO vertaling_revisie(id, revisie, sha256, bytes, sleutel, gemaakt) VALUES($i, $r, $h, $n, $s, $t)",
                ("$i", id), ("$r", nieuw), ("$h", sha), ("$n", inhoud.Length), ("$s", sleutel), ("$t", nu));
            JlDatabase.Voer(v, "UPDATE vertaling SET bron_sha256 = $b, herkomst = $herkomst, revisie = $r, sha256 = $h, model_id = $m, model_revisie = $mr, sleutel = $s, "
                + "status = 'klaar', reden = NULL, te_lang = $l, gewijzigd = $t WHERE id = $i",
                ("$i", id), ("$b", bronSha), ("$herkomst", Herkomst), ("$r", nieuw), ("$h", sha), ("$m", status.ModelId), ("$mr", status.Revisie), ("$s", sleutel),
                ("$l", uitvoer.TeLang), ("$t", nu));
            return nieuw;
        });

        return new JsonObject { ["klaar"] = new JsonObject { ["translation_id"] = id, ["revision"] = revisie, ["cues"] = uitvoer.Cues, ["too_long_cues"] = uitvoer.TeLang } };
    }

    private string? UitGeheugen(string sleutel) => Db.Met(v => JlDatabase.Scalar(v, "SELECT doel FROM vertaalgeheugen WHERE sleutel = $s", ("$s", sleutel)) as string);

    private JsonObject Fout(string? id, string code, string? reden = null)
    {
        if (id is not null)
        {
            ZetVertaalStatus(id, "mislukt", reden is null ? code : code + ":" + reden);
        }

        return new JsonObject { ["fout"] = code };
    }

    private void ZetVertaalStatus(string id, string status, string? reden) => Db.Met(v => JlDatabase.Voer(v,
        "UPDATE vertaling SET status = $s, reden = $r, gewijzigd = $t WHERE id = $i", ("$i", id), ("$s", status), ("$r", reden), ("$t", _klok.GetUtcNow().ToUnixTimeSeconds())));
}
