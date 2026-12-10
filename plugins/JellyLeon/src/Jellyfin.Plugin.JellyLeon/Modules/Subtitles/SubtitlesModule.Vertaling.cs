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

/// <summary>
/// De stand van één machinevertaling (B03-045, S-P5-105): de huidige revisie, de beoordeling (<see cref="Status"/>, de statussen van B03 F3.5.2
/// plus <c>concept</c> zolang er nog geen revisie is) en de stand van de laatste taak (<see cref="Taak"/>: <c>ingepland</c>, <c>klaar</c> of
/// <c>mislukt</c>, met <see cref="Reden"/>). <see cref="Versie"/> telt elke wijziging van revisie of beoordeling (BL1: deel van de ETag).
/// </summary>
internal sealed record Vertaling(string Id, Guid Item, string Ondertitel, string DoelTaal, string Herkomst, int Revisie, string? Sha256, string? ModelId,
    string? ModelRevisie, string Status, string? Reden, int TeLang, string Taak, double? Score, string? Qc, string? Beslis, string? Video, Guid? Bibliotheek,
    Guid? Serie, long Gewijzigd, long Versie = 0)
{
    /// <summary>De statussen van B03 F3.5.2 (TranslationSummary) plus <c>concept</c> (nog geen revisie).</summary>
    public static readonly string[] Statussen = ["concept", "te_beoordelen", "gepubliceerd", "afgekeurd", "verborgen", "vervangen_door_menselijk", "opnieuw_controleren", "wees"];

    /// <summary>Gets de ETag (If-Match bij corrigeren en beoordelen): revisie én wijzigingsteller, zodat ook een beoordeling de ETag verandert.</summary>
    public string Etag => string.Create(CultureInfo.InvariantCulture, $"\"r{Revisie}-v{Versie}\"");

    internal static Vertaling Uit(object?[] r) => new((string)r[0]!, Guid.ParseExact((string)r[1]!, "N"), (string)r[2]!, (string)r[3]!, (string)r[4]!,
        (int)(long)r[5]!, r[6] as string, r[7] as string, r[8] as string, (string)r[9]!, r[10] as string, (int)(long)r[11]!, (string)r[12]!, r[13] as double?,
        r[14] as string, r[15] as string, r[16] as string, r[17] is string b ? Guid.ParseExact(b, "N") : null, r[18] is string se ? Guid.ParseExact(se, "N") : null,
        (long)r[19]!, (long)r[20]!);

    /// <summary>De samenvatting voor route 1 (B03 F3.5.2 <c>TranslationSummary</c>).</summary>
    public JsonObject Samenvatting() => new()
    {
        ["translation_id"] = Id,
        ["kind"] = "machine",
        ["status"] = Status,
        ["source_language"] = "en",
        ["engine"] = ModelId is null ? null : "mt_app",
        ["model"] = ModelId,
        ["revision"] = Revisie,
        ["quality_score"] = Score ?? 0,
        ["published_track_key"] = null,
        ["etag"] = Etag,
        ["updated_at"] = Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Gewijzigd)),
    };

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
        ["reason"] = Beslis,
        ["quality_score"] = Score,
        ["job_status"] = Taak,
        ["job_error"] = Reden,
        ["too_long_cues"] = TeLang,
        ["etag"] = Etag,
        ["updated_at"] = Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Gewijzigd)),
    };
}

/// <summary>
/// Taaktype <c>subtitle.translate</c> (S-P5-104, B03-045): standaard uit (vertalen staat uit tot de beheerder het aanzet en de motor
/// beschikbaar is). De planner kiest het moment (vensters, rustbudget, pauze bij een kijksessie); de module voert de taak zelf uit
/// (<see cref="IBatchUitkomst.VoerZelfUitAsync"/>), omdat het geheim van de motor nooit naar de werker mag (ADR-0053). De bron wordt
/// alleen gelezen; de vertaalde SRT komt in de eigen opslag (<c>vertalingen/&lt;id&gt;/rNNN.srt</c>) met herkomst <c>machinevertaling</c>.
/// Idempotent op de sha256 van de bron, het model en de pijplijnversie. Na de vertaling volgt de kwaliteitscontrole (S-P5-105,
/// <see cref="VertaalKwaliteit"/>): afgekeurd, te beoordelen of (alleen met AutoPublish en een kalibratie die het toestaat) gepubliceerd.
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

    // S-P5-105/106: additief. status wordt de beoordeling, taak de stand van de laatste vertaaltaak; revisies krijgen soort en auteur
    // (correctie of herstel door een beheerder); woordenlijst per bereik; een audit per actie (zonder tekst en zonder geheimen).
    private const string BeoordelingSchema = """
        ALTER TABLE vertaling ADD COLUMN taak TEXT NOT NULL DEFAULT 'ingepland';
        ALTER TABLE vertaling ADD COLUMN score REAL;
        ALTER TABLE vertaling ADD COLUMN qc TEXT;
        ALTER TABLE vertaling ADD COLUMN beslis TEXT;
        ALTER TABLE vertaling ADD COLUMN video TEXT;
        ALTER TABLE vertaling ADD COLUMN bibliotheek TEXT;
        ALTER TABLE vertaling ADD COLUMN serie TEXT;
        UPDATE vertaling SET taak = CASE status WHEN 'klaar' THEN 'klaar' WHEN 'mislukt' THEN 'mislukt' ELSE 'ingepland' END,
            status = CASE WHEN revisie > 0 THEN 'te_beoordelen' ELSE 'concept' END;
        ALTER TABLE vertaling_revisie ADD COLUMN soort TEXT NOT NULL DEFAULT 'machine';
        ALTER TABLE vertaling_revisie ADD COLUMN auteur TEXT;
        ALTER TABLE vertaling_revisie ADD COLUMN score REAL;
        CREATE TABLE woordenlijst(scope TEXT NOT NULL, scope_id TEXT NOT NULL, termen TEXT NOT NULL, revisie INTEGER NOT NULL, gewijzigd INTEGER NOT NULL,
            PRIMARY KEY(scope, scope_id));
        CREATE TABLE vertaling_audit(nr INTEGER PRIMARY KEY AUTOINCREMENT, id TEXT NOT NULL, actie TEXT NOT NULL, revisie INTEGER NOT NULL, wie TEXT NOT NULL,
            gemaakt INTEGER NOT NULL);
        """;

    // JL-P5-B ronde 2: additief. versie = wijzigingsteller (ETag, BL1); geheugen = cue-indexen uit het vertaalgeheugen (route 6); feedback per
    // gebruiker (route 9); woordenlijstvoorstellen (S-P5-106 Bouw 5). De ene UPDATE zet de vervallen tussenstatus goedgekeurd terug naar
    // te_beoordelen: goedkeuren publiceert voortaan in één stap (B03 F3.5.2 route 8), dus zo'n vertaling vraagt opnieuw een goedkeuring.
    private const string FeedbackSchema = """
        ALTER TABLE vertaling ADD COLUMN versie INTEGER NOT NULL DEFAULT 0;
        ALTER TABLE vertaling_revisie ADD COLUMN geheugen TEXT;
        CREATE TABLE vertaling_feedback(id TEXT NOT NULL, gebruiker TEXT NOT NULL, oordeel TEXT NOT NULL, redenen TEXT NOT NULL, gemaakt INTEGER NOT NULL,
            PRIMARY KEY(id, gebruiker));
        CREATE TABLE woordenlijst_voorstel(scope TEXT NOT NULL, scope_id TEXT NOT NULL, bron TEXT NOT NULL, aantal INTEGER NOT NULL,
            PRIMARY KEY(scope, scope_id, bron));
        UPDATE vertaling SET status = 'te_beoordelen' WHERE status = 'goedgekeurd';
        """;

    private const string VertalingKolommen = "id, item, ondertitel, doel_taal, herkomst, revisie, sha256, model_id, model_revisie, status, reden, te_lang, "
        + "taak, score, qc, beslis, video, bibliotheek, serie, gewijzigd, versie";

    private readonly IMtVertaalClient? _vertaler;
    private readonly TimeProvider _klok = TimeProvider.System;
    private readonly Core.Outbox.Outbox? _outbox;
    private readonly Core.Modules.IModuleSwitches? _schakelaars;

    /// <summary>Initializes a new instance of the <see cref="SubtitlesModule"/> class met de vertaalmotor (S-P5-104) en de outbox (S-P5-107).</summary>
    public SubtitlesModule(JlPaths paden, Core.Secrets.SecretStore geheimen, IMtVertaalClient vertaler, TimeProvider klok, Core.Outbox.Outbox outbox,
        Core.Modules.IModuleSwitches schakelaars)
        : this(paden, geheimen)
    {
        _vertaler = vertaler;
        _klok = klok;
        _outbox = outbox;
        _schakelaars = schakelaars;
    }

    /// <summary>Gets de map met het kalibratiebestand (B03-046); de meting zelf maakt het, de plugin leest het alleen.</summary>
    internal string KalibratieMap => Path.Combine(_paden.ModuleDir(ModuleSlug), "kalibratie");

    /// <summary>Gets de huidige kalibratiestand (geen of ongeldig bestand = AutoPublish mag niet aan).</summary>
    public Kalibratie Kalibratie => VertaalKwaliteit.LeesKalibratie(KalibratieMap);

    /// <summary>Gets de map met de machinevertalingen (eigen opslag, nooit in een mediamap).</summary>
    internal string VertaalMap => Path.Combine(_paden.ModuleDir(ModuleSlug), "vertalingen");

    internal static string VertalingId(string ondertitel) => CacheSleutel("vertaling\n" + ondertitel)[..32];

    internal string VertalingPad(string id, int revisie) => Path.Combine(VertaalMap, id, string.Create(CultureInfo.InvariantCulture, $"r{revisie:D3}.srt"));

    public Vertaling? VertalingVan(string id) => Db.Met(v => JlDatabase.Rijen(v, $"SELECT {VertalingKolommen} FROM vertaling WHERE id = $i", ("$i", id))
        .Select(Vertaling.Uit).FirstOrDefault());

    public IReadOnlyList<Vertaling> Vertalingen(Guid item) => Db.Met(v => JlDatabase.Rijen(v, $"SELECT {VertalingKolommen} FROM vertaling WHERE item = $i ORDER BY id",
        ("$i", item.ToString("N"))).Select(Vertaling.Uit).ToList());

    /// <summary>Zet een vertaaltaak klaar (taak <c>ingepland</c>); een bestaande revisie en haar beoordeling blijven staan. Geeft het ID.</summary>
    public string PlanVertaling(Guid item, string ondertitel, string doelTaal, string? video = null, Guid? bibliotheek = null, Guid? serie = null)
    {
        var id = VertalingId(ondertitel);
        var nu = _klok.GetUtcNow().ToUnixTimeSeconds();
        Db.Met(v => JlDatabase.Voer(v, "INSERT INTO vertaling(id, item, ondertitel, doel_taal, status, taak, video, bibliotheek, serie, gewijzigd) "
            + "VALUES($i, $it, $o, $d, 'concept', 'ingepland', $v, $b, $s, $t) "
            + "ON CONFLICT(id) DO UPDATE SET item = $it, doel_taal = $d, taak = 'ingepland', reden = NULL, video = COALESCE($v, video), "
            + "bibliotheek = COALESCE($b, bibliotheek), serie = COALESCE($s, serie), gewijzigd = $t",
            ("$i", id), ("$it", item.ToString("N")), ("$o", ondertitel), ("$d", doelTaal), ("$v", video), ("$b", bibliotheek?.ToString("N")),
            ("$s", serie?.ToString("N")), ("$t", nu)));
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
        var huidige = Db.Met(v => JlDatabase.Rijen(v, "SELECT sleutel, soort FROM vertaling_revisie WHERE id = $i AND revisie = $r", ("$i", id), ("$r", vertaling.Revisie))
            .FirstOrDefault());
        if ((huidige is not null && (string)huidige[1]! != "machine") || ((huidige?[0] as string) == sleutel && VertaalInhoud(vertaling) is not null))
        {
            // Dezelfde bron, hetzelfde model en dezelfde pijplijn: geen nieuwe revisie. Een menselijke revisie (correctie of herstel)
            // wordt nooit door een machinerevisie vervangen.
            ZetTaak(id, "klaar", null);
            return new JsonObject { ["klaar"] = new JsonObject { ["translation_id"] = id, ["revision"] = vertaling.Revisie, ["unchanged"] = true } };
        }

        if (VertaalPijplijn.Lees(new UTF8Encoding(false, false).GetString(bron)) is not { } cues)
        {
            return Fout(id, "vertaling_ongeldig", "geen_cues");
        }

        var plan = VertaalPijplijn.Plan(cues, null, Termen(vertaling));
        var vertaald = new Dictionary<string, string>(StringComparer.Ordinal);
        var open = new List<MtSegment>();
        var geheugen = new SortedSet<int>();
        foreach (var segment in plan.Segmenten)
        {
            if (UitGeheugen(VertaalPijplijn.GeheugenSleutel(segment.Tekst, vertaling.DoelTaal)) is { } bekend)
            {
                vertaald[segment.Id] = bekend;
                geheugen.UnionWith(segment.Plaatsen.Select(p => p.Cue));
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
        // BL2: NieuweRevisie controleert in de schrijftransactie dat revisie en beoordeling sinds het begin van deze taak niet veranderd zijn
        // (een menselijke correctie, herstel of beoordeling tijdens de vertaling). Zo ja: niets opslaan, de menselijke stand blijft.
        if (NieuweRevisie(vertaling, inhoud, "machine", null, cues, sleutel, null, geheugen, v =>
            JlDatabase.Voer(v, "UPDATE vertaling SET bron_sha256 = $b, herkomst = $herkomst, model_id = $m, model_revisie = $mr, sleutel = $s, taak = 'klaar', "
                + "reden = NULL, te_lang = $l WHERE id = $i",
                ("$i", id), ("$b", bronSha), ("$herkomst", Herkomst), ("$m", status.ModelId), ("$mr", status.Revisie), ("$s", sleutel), ("$l", uitvoer.TeLang))) is not { } revisie)
        {
            ZetTaak(id, "klaar", "gewijzigd_tijdens_vertaling");
            var nu = VertalingVan(id)!;
            return new JsonObject { ["klaar"] = new JsonObject { ["translation_id"] = id, ["revision"] = nu.Revisie, ["unchanged"] = true } };
        }

        return new JsonObject { ["klaar"] = new JsonObject { ["translation_id"] = id, ["revision"] = revisie, ["cues"] = uitvoer.Cues, ["too_long_cues"] = uitvoer.TeLang } };
    }

    private string? UitGeheugen(string sleutel) => Db.Met(v => JlDatabase.Scalar(v, "SELECT doel FROM vertaalgeheugen WHERE sleutel = $s", ("$s", sleutel)) as string);

    private JsonObject Fout(string? id, string code, string? reden = null)
    {
        if (id is not null)
        {
            ZetTaak(id, "mislukt", reden is null ? code : code + ":" + reden);
            if (code == "vertaling_ongeldig")
            {
                // Een kapot motorantwoord is een blokkade (F3.5.5 rejected); een onbereikbare motor niet (dat is de motorstand).
                MeldVertaling("media.subtitle.rejected", id, new JsonObject { ["blockers"] = new JsonArray("vertaling_ongeldig") });
            }
        }

        return new JsonObject { ["fout"] = code };
    }

    private void ZetTaak(string id, string taak, string? reden) => Db.Met(v => JlDatabase.Voer(v,
        "UPDATE vertaling SET taak = $s, reden = $r, gewijzigd = $t WHERE id = $i", ("$i", id), ("$s", taak), ("$r", reden), ("$t", _klok.GetUtcNow().ToUnixTimeSeconds())));
}
