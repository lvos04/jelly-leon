using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Media;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Werker;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Core.Planner;

/// <summary>
/// De ene planner van de plugin (B03-018, plan §10.7). Hij meet (sessies, MediaGuard, mediamappen, werker, leesfouten),
/// laat <see cref="PlannerRegels"/> beslissen en zet de werker stil of laat hem verder gaan. Bij het begin van elke
/// kijksessie gaat het pauzesein meteen uit; een tik om de twee seconden vangt alles op wat een gebeurtenis mist.
/// De pauze bij een kijksessie hangt aan geen enkele schakelaar en is niet uit te zetten.
/// Sinds S-G1-36 voert hij ook uit: uit de ene <see cref="BatchWachtrij"/> hooguit één zware taak tegelijk, gemeten bij
/// elke tik en gestopt boven de grens (twee kernen, 1 GiB, nice 19 en ionice idle).
/// </summary>
internal sealed class BatchPlanner : IHostedService, IDisposable
{
    /// <summary>Interval van de controletik in seconden; ruim binnen de vijf seconden van de pauze-eis.</summary>
    public const int TikSeconden = 2;

    /// <summary>Zonder beheerdersverzoek vraagt de planner de modules hooguit zo vaak om nieuwe taken.</summary>
    public const int VulUren = 24;

    private readonly ISessieBron _sessies;
    private readonly MediaGuardClient _mediaGuard;
    private readonly IMediaMappen _media;
    private readonly IWerker _werker;
    private readonly LeesfoutBreker _breker;
    private readonly BudgetBeslisser _budget;
    private readonly TimeProvider _klok;
    private readonly ILogger<BatchPlanner> _log;
    private readonly BatchWachtrij _rij;
    private readonly IModuleSwitches _schakelaars;
    private readonly object _slot = new();
    private readonly Dictionary<string, (int Aantal, double Seconden)> _duur = new(StringComparer.Ordinal);
    private BatchTaak? _lopend;
    private DateTimeOffset? _lopendSinds;
    private (double Cpu, double Tijd)? _vorigeMeting;
    private JsonObject? _meting;
    private string? _afbraak;
    private BatchTaak? _onderbroken;
    private CancellationTokenSource? _zelfAnnulering;
    private string? _laatsteAfbraak;
    private string? _laatsteFout;
    private int _afgebroken;
    private int _klaar;
    private int _mislukt;
    private bool _beheerderNu;
    private DateTimeOffset? _gevuld;
    private int _meten;
    private DateTimeOffset _rustSinds;
    private DateTimeOffset? _laatsteStart;
    private DateTimeOffset? _pauzeGevraagdOp;
    private bool _stil;
    private ITimer? _timer;
    private int _bezig;

    public BatchPlanner(ISessieBron sessies, MediaGuardClient mediaGuard, IMediaMappen media, IWerker werker, LeesfoutBreker breker, BudgetBeslisser budget,
        BatchWachtrij rij, IModuleSwitches schakelaars, TimeProvider klok, ILogger<BatchPlanner> log)
    {
        _rij = rij;
        _schakelaars = schakelaars;
        _sessies = sessies;
        _mediaGuard = mediaGuard;
        _media = media;
        _werker = werker;
        _breker = breker;
        _budget = budget;
        _klok = klok;
        _log = log;

        // Na een herstart is niet bekend wanneer er voor het laatst gekeken is: de rusttijd begint opnieuw.
        _rustSinds = klok.GetUtcNow();
    }

    /// <summary>Gets a value indicating whether dit de NAS is; alleen <see cref="PlannerRegels.OntwikkelVlag"/>=1 zegt van niet (fail-closed).</summary>
    internal bool OpDeNas { get; init; } = PlannerRegels.OpDeNas(Environment.GetEnvironmentVariable);

    /// <summary>Gets de mountcontrole per mediamap; alleen een test vervangt haar (een alleen-lezen mount is daar niet te maken).</summary>
    internal Func<string, MountCheck.Uitkomst> Mount { get; init; } = MountCheck.BeoordeelBibliotheek;

    /// <summary>Gets de cgroup-marge van dit moment; alleen een test vervangt haar.</summary>
    internal Func<long?> Marge { get; init; } = () => CgroupMarge.Lees();

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _sessies.Gestart += BijStart;
        _sessies.Gestopt += BijStop;
        _timer = _klok.CreateTimer(_ => Tik(), null, TimeSpan.FromSeconds(TikSeconden), TimeSpan.FromSeconds(TikSeconden));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _sessies.Gestart -= BijStart;
        _sessies.Gestopt -= BijStop;
        _timer?.Dispose();
        _timer = null;
        return Task.CompletedTask;
    }

    public void Dispose() => _timer?.Dispose();

    /// <summary>Meet de stand van dit moment. Leest alleen; wijzigt niets buiten de eigen rusttijd.</summary>
    public PlannerStand Meet()
    {
        var nu = _klok.GetUtcNow();
        var sessies = _sessies.Lees();
        DateTimeOffset rust;
        lock (_slot)
        {
            if (sessies.Sessies > 0)
            {
                _rustSinds = nu;
            }

            rust = _rustSinds;
        }

        var mg = _mediaGuard.Beeld;

        // Stil is: de encoder is niet aantoonbaar bereikbaar, een lane staat op pauze of de kijkpauze van MediaGuard loopt.
        var gepauzeerd = mg.EncoderBereikbaar != true || mg.KijkpauzeActief == true || mg.Lanes.Any(l => l.Paused == true);
        var paden = _media.Paden();
        var uitkomsten = paden.Select(Mount).ToList();
        var media = uitkomsten.Contains(MountCheck.Uitkomst.Schrijfbaar)
            ? MountCheck.Uitkomst.Schrijfbaar
            : uitkomsten.Count > 0 && uitkomsten.All(u => u == MountCheck.Uitkomst.AlleenLezen) ? MountCheck.Uitkomst.AlleenLezen : MountCheck.Uitkomst.Onbekend;
        return new PlannerStand(
            nu,
            TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(nu, _klok.LocalTimeZone).DateTime),
            sessies.Sessies,
            sessies.SoftwareTranscodes,
            rust,
            mg.Status,
            gepauzeerd,
            _budget.VoorBatch(mg, OpDeNas),
            media,
            _werker.Klaar,
            _breker.Open,
            Marge(),
            mg.Noodstop == true,
            OpDeNas,
            PlannerVenster.Uit(_schakelaars.Planner));
    }

    /// <summary>Het besluit van dit moment voor één kostenklasse.</summary>
    public bool Mag(Kostenklasse klasse, bool beheerderNu = false) => PlannerRegels.Mag(PlannerRegels.Beslis(Meet(), beheerderNu), klasse);

    /// <summary>Het besluit van dit moment voor één jobtype: de kostenklasse en wat alleen dat jobtype tegenhoudt.</summary>
    public bool Mag(string jobType) => Reden(jobType) is null;

    /// <summary>Waarom dit jobtype nu niet mag (vast woord), of null als het mag.</summary>
    public string? Reden(string jobType)
    {
        var stand = Meet();
        var besluit = PlannerRegels.Beslis(stand);
        return PlannerRegels.Tegengehouden(jobType, stand.OpDeNas)
            ?? (PlannerRegels.Mag(besluit, PlannerRegels.Kosten(jobType)) ? null : besluit.Reden);
    }

    /// <summary>Eén controleronde: meten, beslissen en de werker stilzetten of laten doorgaan. Gooit nooit.</summary>
    public void Tik()
    {
        if (Interlocked.Exchange(ref _bezig, 1) == 1)
        {
            return;
        }

        try
        {
            bool beheerder;
            lock (_slot)
            {
                beheerder = _beheerderNu;
            }

            var stand = Meet();
            var besluit = PlannerRegels.Beslis(stand, beheerder);
            bool wasStil;
            lock (_slot)
            {
                wasStil = _stil;
                _stil = !besluit.Zwaar;
                if (_stil && !wasStil)
                {
                    _pauzeGevraagdOp = _klok.GetUtcNow();
                }
            }

            _ = besluit.Zwaar ? StuurAsync(false) : StuurAsync(true);
            if (besluit.Zwaar)
            {
                Verdeel(stand, beheerder);
            }

            _ = BewaakAsync();
        }
#pragma warning disable CA1031 // De planner mag de server nooit laten stoppen; een mislukte ronde is "niet beslist", dus geen batch.
        catch (Exception fout)
#pragma warning restore CA1031
        {
            // Fail-closed: zonder meting geen besluit, dus de werker gaat stil en krijgt nooit een hervat-sein.
            _log.LogWarning("Jelly Leon planner: controleronde mislukt ({Soort}); de werker krijgt het pauzesein.", fout.GetType().Name);
            _ = StuurAsync(true);
            lock (_slot)
            {
                if (!_stil)
                {
                    _pauzeGevraagdOp = _klok.GetUtcNow();
                }

                _stil = true;
            }
        }
        finally
        {
            Interlocked.Exchange(ref _bezig, 0);
        }
    }

    /// <summary>De stand voor de beheerder: alleen aantallen, tijden en vaste woorden.</summary>
    public JsonObject Status()
    {
        var stand = Meet();
        bool beheerder;
        lock (_slot)
        {
            beheerder = _beheerderNu;
        }

        var besluit = PlannerRegels.Beslis(stand, beheerder);
        DateTimeOffset? start;
        DateTimeOffset? gevraagd;
        lock (_slot)
        {
            start = _laatsteStart;
            gevraagd = _pauzeGevraagdOp;
        }

        var bevestigd = _werker.PauzeBevestigdOp;
        long? latentie = start is DateTimeOffset s && bevestigd is DateTimeOffset b && b >= s ? (long)(b - s).TotalMilliseconds : null;
#pragma warning disable CA1308 // De woorden zijn kleine letters in de API.
        var mediaGuard = stand.MediaGuard.ToString().ToLowerInvariant();
#pragma warning restore CA1308
        return new JsonObject
        {
            ["observed_at"] = Outbox.Outbox.Iso(stand.Nu),
            ["zwaar_toegestaan"] = besluit.Zwaar,
            ["licht_toegestaan"] = besluit.Licht,
            ["reden"] = besluit.Reden,
            ["redenen"] = new JsonArray(besluit.Redenen.Select(r => (JsonNode)r).ToArray()),
            ["sessies"] = stand.Sessies,
            ["software_transcodes"] = stand.SoftwareTranscodes,
            ["rust_sinds"] = Outbox.Outbox.Iso(stand.RustSinds),
            ["laatste_sessiestart"] = start is DateTimeOffset st ? Milli(st) : null,
            ["pauze_gevraagd_op"] = gevraagd is DateTimeOffset g ? Milli(g) : null,
            ["pauze_bevestigd_op"] = bevestigd is DateTimeOffset bv ? Milli(bv) : null,
            ["pauze_latentie_ms"] = latentie,
            ["mediaguard"] = mediaGuard,
            ["media_mount"] = stand.Media switch
            {
                MountCheck.Uitkomst.AlleenLezen => "alleen_lezen",
                MountCheck.Uitkomst.Schrijfbaar => "schrijfbaar",
                _ => "onbekend",
            },
            ["werker"] = _werker.Stand,
            ["werker_reden"] = _werker.Reden,
            ["leesfouten"] = _breker.Status(),
            ["nachtvenster"] = (stand.Venster ?? PlannerVenster.Standaard).Bevat(stand.LokaleTijd),
            ["op_de_nas"] = stand.OpDeNas,
            ["mediaguard_noodstop"] = stand.MediaGuardNoodstop,
            ["wachtrij"] = Wachtrij(),
            ["achterstand"] = Achterstand(),
            ["taaktypen"] = Taaktypen(stand),
            ["mediaguard_in_encode"] = _mediaGuard.Beeld.InEncode?.Count ?? 0,
            ["cgroup_marge_bytes"] = stand.CgroupMargeBytes,
            ["grenzen"] = new JsonObject
            {
                ["zware_taken"] = PlannerRegels.MaxZwareTaken,
                ["threads"] = PlannerRegels.MaxThreads,
                ["batch_bytes"] = PlannerRegels.MaxBatchBytes,
                ["pauze_seconden"] = PlannerRegels.PauzeBinnenSeconden,
                ["hervat_minuten"] = PlannerRegels.HervatNaMinuten,
                ["venster"] = (stand.Venster ?? PlannerVenster.Standaard).Tekst,
                ["alleen_venster"] = (stand.Venster ?? PlannerVenster.Standaard).AlleenVenster,
                ["kernmarge"] = PlannerRegels.KernMarge,
                ["nice"] = 19,
                ["ionice"] = "idle",
            },
            ["budget"] = _budget.Status(_mediaGuard.Beeld, stand.Nu, stand.OpDeNas),
        };
    }

    /// <summary>
    /// Het uitdrukkelijke beheerdersverzoek "nu analyseren": vult de wachtrij uit de modules en laat zwaar werk toe tot de
    /// wachtrij leeg is, ook bij een kijksessie, maar alleen als het nu mag (genoeg marge, geen software-transcode, geen
    /// harde stilstandreden). Anders <see cref="Errors.Fouten.Conflict(string)"/> met de reden; er verandert dan niets.
    /// </summary>
    public JsonObject NuAnalyseren()
    {
        var besluit = PlannerRegels.Beslis(Meet(), beheerderNu: true);
        if (!besluit.Zwaar)
        {
            throw Errors.Fouten.Conflict(besluit.Reden);
        }

        var nu = _klok.GetUtcNow();
        _rij.Vul(_media.Paden());
        lock (_slot)
        {
            _gevuld = nu;
            if (_rij.Aantal == 0 && _lopend is null)
            {
                throw Errors.Fouten.Conflict("geen_taken");
            }

            _beheerderNu = true;
        }

        Tik();
        return Status();
    }

    /// <summary>Alleen vaste woorden uit het werkercontract naar de beheerroute; al het andere wordt "onbekend".</summary>
    internal static string FoutWoord(string? code) => code switch
    {
        null => "geen_antwoord",
        "validation_error" or "not_found" or "media_read_failed" or "media_decode_failed" or "media_changed"
            or "storage_unavailable" or "dependency_unavailable" or "engine_unavailable" or "capability_unavailable" or "vertaling_ongeldig" => code,
        _ => "onbekend",
    };

    private static string Milli(DateTimeOffset moment) => moment.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    private void BijStart(object? sender, EventArgs e)
    {
        // Regel G6a: elke kijksessie pauzeert, ook Direct Play. Eerst het sein, dan pas de rest; nooit wachten of gooien.
        // De enige uitzondering is een lopend beheerdersverzoek "nu" dat ook met deze sessie nog mag (marge, geen transcode).
        var nu = _klok.GetUtcNow();
        bool beheerder;
        lock (_slot)
        {
            _laatsteStart = nu;
            _rustSinds = nu;
            beheerder = _beheerderNu;
        }

        if (beheerder && MagBeheerderDoor())
        {
            return;
        }

        BatchTaak? breek;
        CancellationTokenSource? zelf;
        lock (_slot)
        {
            _pauzeGevraagdOp = nu;
            _stil = true;

            // Een brok van de volledige controle (niveau 2) wacht niet gepauzeerd tot 10 min later: na het pauzesein wordt het
            // afgebroken (geen achterblijvend ffmpeg-proces) en later vanaf hetzelfde checkpoint opnieuw gedaan (S-G3-12).
            breek = _lopend is { } l && PlannerRegels.KwaliteitNiveau(l.JobType) == "2" && _onderbroken is null ? l : null;
            _onderbroken ??= breek;

            // B3 (audit N5): een taak die de module zelf uitvoert (subtitle.translate) stopt ook; na afloop gaat zij terug in de wachtrij.
            zelf = _zelfAnnulering;
            if (zelf is not null)
            {
                _onderbroken ??= _lopend;
            }
        }

        if (zelf is not null)
        {
            try
            {
                zelf.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // De taak was net klaar; niets meer te stoppen.
            }
        }

        _ = breek is null ? StuurAsync(true) : PauzeerEnBreekAfAsync();
    }

    private async Task PauzeerEnBreekAfAsync()
    {
        await StuurAsync(true).ConfigureAwait(false);
        try
        {
            await _werker.BreekAfAsync(CancellationToken.None).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Een werker die niet antwoordt mag het afspelen nooit raken; de taak telt dan als afgebroken.
        catch (Exception fout)
#pragma warning restore CA1031
        {
            _log.LogWarning("Jelly Leon planner: afbreken van de volledige controle mislukt ({Soort}).", fout.GetType().Name);
        }
    }

    private bool MagBeheerderDoor()
    {
        try
        {
            return PlannerRegels.Beslis(Meet(), beheerderNu: true).Zwaar;
        }
#pragma warning disable CA1031 // Niet te meten is niet toegestaan: dan geldt de gewone pauze.
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    /// <summary>De gemeten gemiddelde duur van een jobtype in seconden, of null zonder meting.</summary>
    public double? GemiddeldeDuur(string jobType)
    {
        lock (_slot)
        {
            return _duur.TryGetValue(jobType, out var d) && d.Aantal > 0 ? d.Seconden / d.Aantal : null;
        }
    }

    /// <summary>
    /// Start de volgende taak als er geen loopt; vult de rij hooguit eens per <see cref="VulUren"/> uur. Een taak die alleen
    /// voor haar jobtype is tegengehouden (<see cref="PlannerRegels.Tegengehouden"/>) of een bestand dat MediaGuard nu
    /// encodeert of verifieert, blijft staan.
    /// </summary>
    private void Verdeel(PlannerStand stand, bool beheerder)
    {
        var nu = stand.Nu;
        var mg = _mediaGuard.Beeld;
        bool Mag(BatchTaak t) => PlannerRegels.Tegengehouden(t.JobType, stand.OpDeNas) is null && !mg.Encodeert(t.Bron);
        lock (_slot)
        {
            if (_lopend is not null)
            {
                return;
            }
        }

        if (_rij.Aantal == 0 && !beheerder)
        {
            DateTimeOffset? gevuld;
            lock (_slot)
            {
                gevuld = _gevuld;
            }

            if (gevuld is null || nu - gevuld >= TimeSpan.FromHours(VulUren))
            {
                _rij.Vul(_media.Paden());
                lock (_slot)
                {
                    _gevuld = nu;
                }
            }
        }

        BatchTaak? taak;
        lock (_slot)
        {
            if (_lopend is not null)
            {
                return;
            }

            if (!_rij.ProbeerNeem(out taak, Mag) || taak is null)
            {
                // Het verzoek "nu" geldt tot de wachtrij leeg is.
                _beheerderNu = false;
                return;
            }

            _lopend = taak;
            _lopendSinds = nu;
            _vorigeMeting = null;
            _meting = null;
            _afbraak = null;
        }

        _ = VoerUitAsync(taak, nu);
    }

    private async Task VoerUitAsync(BatchTaak taak, DateTimeOffset begin)
    {
        JsonObject? antwoord = null;
        try
        {
            var verzoek = PlannerRegels.IsTekstTaak(taak.JobType)
                ? (_rij.Modules.FirstOrDefault(m => m.Slug == taak.Module) as IBatchUitkomst)?.Verzoek(taak) ?? new JsonObject { ["taak"] = taak.JobType, ["bron"] = taak.Bron }
                : PlannerRegels.KwaliteitNiveau(taak.JobType) is string niveau
                    ? niveau is "2" or "verify"
                        ? new JsonObject { ["taak"] = "kwaliteit", ["bron"] = taak.Bron, ["niveau"] = niveau, ["van_s"] = taak.Van ?? 0 }
                        : new JsonObject { ["taak"] = "kwaliteit", ["bron"] = taak.Bron, ["niveau"] = niveau }
                : taak.Van is double van
                ? new JsonObject { ["taak"] = "beeldpas", ["bron"] = taak.Bron, ["van_s"] = van, ["fase"] = PlannerRegels.BeeldFase(taak.JobType) }
                    : new JsonObject { ["taak"] = "bestandspas", ["bron"] = taak.Bron, ["afnemer"] = taak.Afnemer };
            using var annulering = new CancellationTokenSource();
            var zelf = (_rij.Modules.FirstOrDefault(m => m.Slug == taak.Module) as IBatchUitkomst)?.VoerZelfUitAsync(taak, annulering.Token);
            if (zelf is not null)
            {
                // shortcut: een kijksessie in het synchrone begin van VoerZelfUitAsync (vóór deze regel) stopt de taak niet; de eerste batch loopt dan nog. Verbeteren als dat in de praktijk merkbaar is.
                lock (_slot)
                {
                    _zelfAnnulering = annulering;
                }
            }

            try
            {
                antwoord = zelf is not null ? await zelf.ConfigureAwait(false) : await _werker.VoerUitAsync(verzoek, CancellationToken.None).ConfigureAwait(false);
            }
            finally
            {
                lock (_slot)
                {
                    _zelfAnnulering = null;
                }
            }
        }
#pragma warning disable CA1031 // Een mislukte taak telt als mislukt; de planner en de server lopen door.
        catch (Exception fout)
#pragma warning restore CA1031
        {
            _log.LogWarning("Jelly Leon planner: zware taak niet uitgevoerd ({Soort}).", fout.GetType().Name);
        }

        var nu = _klok.GetUtcNow();
        string? afbraak;
        bool onderbroken;
        lock (_slot)
        {
            afbraak = _afbraak;
            onderbroken = ReferenceEquals(_onderbroken, taak);
            _onderbroken = null;
            _lopend = null;
            _lopendSinds = null;
            _vorigeMeting = null;
        }

        var code = antwoord?["fout"]?.GetValue<string>();
        if (onderbroken)
        {
            // Door een kijksessie afgebroken brok van de volledige controle: hetzelfde brok later opnieuw (het checkpoint staat in de module).
            _rij.Voeg(taak.Module, taak.JobType, taak.Prioriteit, taak.Bron, taak.Van);
            return;
        }

        if (afbraak is not null)
        {
            // Door de planner zelf gestopt: geen leesfout van het bestand, en niet opnieuw (dezelfde taak zou weer te groot zijn).
            _rij.MeldAfgerond(taak, null, "worker_failed"); // de module zet het item op "niet te controleren"
            return;
        }

        if (code == "worker_unavailable")
        {
            // Op pauze geweigerd: later opnieuw.
            _rij.Voeg(taak.Module, taak.JobType, taak.Prioriteit, taak.Bron, taak.Van);
            return;
        }

        if (antwoord?["klaar"] is JsonObject klaar)
        {
            var seconden = klaar["duur_s"]?.GetValue<double>() ?? (nu - begin).TotalSeconds;
            lock (_slot)
            {
                _klaar++;
                var (aantal, totaal) = _duur.GetValueOrDefault(taak.JobType);
                _duur[taak.JobType] = (aantal + 1, totaal + seconden);
            }

            if (PlannerRegels.IsTekstTaak(taak.JobType) && _rij.Modules.FirstOrDefault(m => m.Slug == taak.Module) is IBatchUitkomst eigenaar)
            {
                try
                {
                    eigenaar.NeemOp(taak, klaar, nu);
                }
#pragma warning disable CA1031 // Een niet te bewaren uitkomst telt niet als mislukte taak; de planner loopt door.
                catch (Exception fout)
#pragma warning restore CA1031
                {
                    _log.LogWarning("Jelly Leon planner: uitkomst van {JobType} niet bewaard ({Soort}).", taak.JobType, fout.GetType().Name);
                }
            }
            _rij.MeldAfgerond(taak, klaar, null);

            // De staartfase is klaar: de vensterfase van hetzelfde bestand volgt (S-G4-17).
            if (taak.JobType == BatchTaak.StaartJob)
            {
                _rij.Voeg(taak.Module, BatchTaak.BeeldJob, taak.Prioriteit, taak.Bron, taak.Van);
            }

            return;
        }

        lock (_slot)
        {
            _mislukt++;
            _laatsteFout = FoutWoord(antwoord is null ? null : code);
        }

        _rij.MeldAfgerond(taak, null, code ?? "worker_failed");

        // Alleen een leesfout van het bestand telt voor de onderbreker, niet een decodeerfout of een werker die niet antwoordt.
        if (code == "media_read_failed" && antwoord?["sleutel"]?.GetValue<string>() is string sleutel && _breker.Meld(sleutel, nu))
        {
            _log.LogWarning("Jelly Leon planner: leesfouten in {Aantal} bestanden; al het batchwerk staat stil.", LeesfoutBreker.Drempel);
            _ = StuurAsync(true);
        }
    }

    /// <summary>Meet de lopende taak en stopt hem boven de grens. Gooit nooit; hooguit één meting tegelijk.</summary>
    private async Task BewaakAsync()
    {
        lock (_slot)
        {
            if (_lopend is null)
            {
                return;
            }
        }

        if (Interlocked.Exchange(ref _meten, 1) == 1)
        {
            return;
        }

        try
        {
            var meting = await _werker.MeetAsync(CancellationToken.None).ConfigureAwait(false);
            if (meting is null)
            {
                return;
            }

            var cpu = meting["cpu_s"]!.GetValue<double>();
            var tijd = meting["tijd_s"]!.GetValue<double>();
            var rss = meting["rss_bytes"]!.GetValue<long>();
            double? kernen = null;
            string? reden;
            lock (_slot)
            {
                if (_lopend is null)
                {
                    return;
                }

                // Een proces dat intussen eindigde haalt CPU-tijd weg: een negatief verschil is geen meting.
                if (_vorigeMeting is var (vCpu, vTijd) && tijd - vTijd >= 0.5 && cpu >= vCpu)
                {
                    kernen = Math.Round((cpu - vCpu) / (tijd - vTijd), 2);
                }

                _vorigeMeting = (cpu, tijd);
                reden = PlannerRegels.Overschrijding(kernen, rss, meting["nice"]!.GetValue<int>(), meting["ionice"]!.GetValue<string>(), meting["kernen"]!.GetValue<int>());
                _meting = new JsonObject
                {
                    ["processen"] = meting["processen"]!.GetValue<int>(),
                    ["threads"] = meting["threads"]!.GetValue<int>(),
                    ["rss_bytes"] = rss,
                    ["kernen_bezig"] = kernen,
                    ["nice"] = meting["nice"]!.GetValue<int>(),
                    ["ionice"] = meting["ionice"]!.GetValue<string>(),
                    ["affiniteit"] = meting["kernen"]!.GetValue<int>(),
                };
                if (reden is not null && _afbraak is null)
                {
                    _afbraak = reden;
                    _laatsteAfbraak = reden;
                    _afgebroken++;
                }
                else
                {
                    reden = null;
                }
            }

            if (reden is not null)
            {
                _log.LogWarning("Jelly Leon planner: zware taak gestopt ({Reden}).", reden);
                await _werker.BreekAfAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // Een onleesbare meting is geen besluit; de volgende tik meet opnieuw.
        catch (Exception fout)
#pragma warning restore CA1031
        {
            _log.LogWarning("Jelly Leon planner: meting van de werker onleesbaar ({Soort}).", fout.GetType().Name);
        }
        finally
        {
            Interlocked.Exchange(ref _meten, 0);
        }
    }

    private JsonObject Wachtrij()
    {
        lock (_slot)
        {
            return new JsonObject
            {
                ["wachtend"] = _rij.Aantal,
                ["beheerder_nu"] = _beheerderNu,
                ["lopend"] = _lopend is BatchTaak t
                    ? new JsonObject { ["module"] = t.Module, ["jobtype"] = t.JobType, ["sinds"] = _lopendSinds is DateTimeOffset z ? Milli(z) : null }
                    : null,
                ["meting"] = _meting?.DeepClone(),
                ["klaar"] = _klaar,
                ["mislukt"] = _mislukt,
                ["afgebroken"] = _afgebroken,
                ["laatste_afbraak"] = _laatsteAfbraak,
                ["laatste_fout"] = _laatsteFout,
            };
        }
    }

    /// <summary>
    /// De aangemelde taaktypen (B03-078): per jobtype de kostenklasse, de kostenschatting per codecklasse, de prioriteit, de
    /// gemeten gemiddelde duur en wat het jobtype nu tegenhoudt.
    /// </summary>
    private JsonArray Taaktypen(PlannerStand stand)
    {
        var lijst = new JsonArray();
        foreach (var module in _rij.Modules.OfType<ITaakKosten>())
        {
            foreach (var k in module.Kosten)
            {
                lijst.Add(new JsonObject
                {
                    ["module"] = ((IJellyLeonModule)module).Slug,
                    ["jobtype"] = k.JobType,
#pragma warning disable CA1308 // De woorden zijn kleine letters in de API.
                    ["kostenklasse"] = PlannerRegels.Kosten(k.JobType).ToString().ToLowerInvariant(),
#pragma warning restore CA1308
                    ["threads"] = k.Threads,
                    ["prioriteit"] = k.Prioriteit,
                    ["per_codec"] = new JsonArray(k.PerCodec.Select(c => (JsonNode)new JsonObject
                    {
                        ["codecklasse"] = c.Codecklasse,
                        ["geheugen_bytes"] = c.GeheugenBytes,
                        ["cpu_s_per_media_s"] = c.CpuSPerMediaS,
                    }).ToArray()),
                    ["gemiddelde_duur_s"] = GemiddeldeDuur(k.JobType),
                    ["tegengehouden"] = PlannerRegels.Tegengehouden(k.JobType, stand.OpDeNas),
                    ["soort"] = "schatting",
                });
            }
        }

        return lijst;
    }

    /// <summary>De achterstand per module: wachtende taken maal de gemeten gemiddelde duur, uitdrukkelijk een schatting.</summary>
    private JsonArray Achterstand()
    {
        var lijst = new JsonArray();
        foreach (var module in _rij.Bronnen)
        {
            var wachtend = _rij.PerJobType(module.Slug);
            long? seconden = 0;
            lock (_slot)
            {
                foreach (var job in module.JobTypes)
                {
                    var n = wachtend.GetValueOrDefault(job);
                    if (n == 0)
                    {
                        continue;
                    }

                    seconden = _duur.TryGetValue(job, out var d) && d.Aantal > 0 && seconden is long s ? s + (long)Math.Ceiling(n * d.Seconden / d.Aantal) : null;
                }
            }

            lijst.Add(new JsonObject
            {
                ["module"] = module.Slug,
                ["wachtend"] = wachtend.Values.Sum(),
                ["seconden"] = seconden,
                ["soort"] = "schatting",
            });
        }

        return lijst;
    }

    private void BijStop(object? sender, EventArgs e)
    {
        lock (_slot)
        {
            _rustSinds = _klok.GetUtcNow();
        }
    }

    private async Task StuurAsync(bool pauze)
    {
        try
        {
            if (pauze)
            {
                await _werker.PauzeerAsync(CancellationToken.None).ConfigureAwait(false);
            }
            else
            {
                await _werker.HervatAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // Een werker die niet antwoordt mag het afspelen nooit raken.
        catch (Exception fout)
#pragma warning restore CA1031
        {
            _log.LogWarning("Jelly Leon planner: sein aan de werker mislukt ({Soort}).", fout.GetType().Name);
        }
    }
}
