using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Core.Werker;

/// <summary>
/// De werkerbewaker (B03-018, ADR-0038): start de analysewerker als kindproces van de server zodra een actieve module
/// jobtypes heeft en <c>/run/jelly-leon</c> veilig is, pingt hem over de unix-socket, en start hem na een einde opnieuw met
/// oplopende wachttijd (0,5 s tot 30 s). Het kindproces is de stam van de werker (een subreaper die de dienst start en na een
/// harde stop alle tools opruimt). De stam leest zijn invoer tot het einde: stopt de server zonder nette stop, dan sluit de
/// pijp en stopt de stam vanzelf. Stand en reden zijn altijd vaste woorden.
/// </summary>
internal sealed class WerkerBewaker : IWerker, IHealthBron, IHostedService, IDisposable
{
    public const string Interpreter = "/opt/jelly-leon/python/bin/python3";

    private static readonly TimeSpan _minWacht = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan _maxWacht = TimeSpan.FromSeconds(30);

    private readonly ModuleRegistry _modules;
    private readonly TimeProvider _klok;
    private readonly ILogger<WerkerBewaker> _log;
    private readonly string _socket;
    private readonly Func<string?> _mapFout;
    private readonly Func<ProcessStartInfo> _opdracht;
    private readonly Func<string> _gebruiker;
    private readonly object _slot = new();
    private readonly CancellationTokenSource _stop = new();
    private Task? _lus;
    private Process? _proces;
    private string _stand = "afwezig";
    private string _reden = "werker_niet_gestart";
    private DateTimeOffset? _laatstePing;
    private DateTimeOffset? _pauzeBevestigd;
    private bool _pauzeGewenst;
    private int _herstarts;
    private string? _uid;
    private int _opgeruimd;

    public WerkerBewaker(ModuleRegistry modules, TimeProvider klok, ILogger<WerkerBewaker> log)
        : this(modules, klok, log, JlPaths.RunWortel + "/werker.sock", () => JlPaths.RunMapFout(JlPaths.RunWortel), StamOpdracht, JlPaths.OpslagGebruiker)
    {
    }

    internal WerkerBewaker(ModuleRegistry modules, TimeProvider klok, ILogger<WerkerBewaker> log, string socket, Func<string?> mapFout, Func<ProcessStartInfo> opdracht, Func<string> gebruiker)
    {
        _modules = modules;
        _klok = klok;
        _log = log;
        _socket = socket;
        _mapFout = mapFout;
        _opdracht = opdracht;
        _gebruiker = gebruiker;
    }

    /// <summary>Gets zo vaak pingt de bewaker een draaiende werker.</summary>
    internal TimeSpan PingInterval { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Gets zo lang wacht de bewaker na een nette stopvraag, daarna stopt hij de hele procesboom hard.</summary>
    internal TimeSpan StopWacht { get; init; } = TimeSpan.FromSeconds(12);

    /// <summary>Gets hoe lang één zware taak (een bestandspas, met pauzes) mag duren voordat het antwoord als verloren telt.</summary>
    internal TimeSpan TaakWacht { get; init; } = TimeSpan.FromHours(24);

    /// <summary>Gets het aantal keren dat een gestarte werker eindigde zonder dat de bewaker dat vroeg.</summary>
    internal int Herstarts
    {
        get
        {
            lock (_slot)
            {
                return _herstarts;
            }
        }
    }

    // Een gepauzeerde werker draait en neemt na het hervat-sein weer taken aan; anders zou een pauze nooit meer opgeheven worden.
    public bool Klaar => Toestand().Stand is "klaar" or "gepauzeerd";

    public string Stand => Toestand().Stand;

    public string Reden => Toestand().Reden;

    public DateTimeOffset? PauzeBevestigdOp
    {
        get
        {
            lock (_slot)
            {
                return _pauzeBevestigd;
            }
        }
    }

    public Task<bool> PauzeerAsync(CancellationToken annulering)
    {
        lock (_slot)
        {
            _pauzeGewenst = true;
        }

        return SeinAsync("pauzeer", annulering);
    }

    public Task<bool> HervatAsync(CancellationToken annulering)
    {
        lock (_slot)
        {
            _pauzeGewenst = false;
        }

        return SeinAsync("hervat", annulering);
    }

    public Task<JsonObject?> VoerUitAsync(JsonObject verzoek, CancellationToken annulering) => VraagAsync(verzoek, TaakWacht, annulering);

    public async Task<JsonObject?> MeetAsync(CancellationToken annulering) =>
        (await VraagAsync("meting", annulering).ConfigureAwait(false))?["meting"] as JsonObject;

    public async Task<bool> BreekAfAsync(CancellationToken annulering) =>
        (await VraagAsync(new JsonObject { ["taak"] = "afbreken" }, TimeSpan.FromSeconds(15), annulering).ConfigureAwait(false))?["stand"]?.GetValue<string>() == "afgebroken";

    public IEnumerable<JsonObject> Checks(DateTimeOffset nu)
    {
        var (stand, reden) = Toestand();
        if (reden == "geen_module_met_jobs")
        {
            return [ConnectorService.Check("worker", "healthy", nu, new JsonObject { ["nodig"] = false, ["reden"] = reden })];
        }

        DateTimeOffset? ping;
        int herstarts;
        lock (_slot)
        {
            ping = _laatstePing;
            herstarts = _herstarts;
        }

        var detail = new JsonObject { ["nodig"] = true, ["reden"] = reden, ["herstarts"] = herstarts };
        // Alleen een geslaagde ping telt; de algemene regel (ouder dan 900 s is onbekend) geldt ook hier.
        return stand is "klaar" or "gepauzeerd" && ping is DateTimeOffset p
            ? [ConnectorService.Check("worker", "healthy", p, detail)]
            : [ConnectorService.Check("worker", "unknown", nu, detail)];
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _lus ??= Task.Run(() => LusAsync(_stop.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_lus is { } lus)
        {
            try
            {
                await lus.WaitAsync(StopWacht + TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception fout) when (fout is TimeoutException or OperationCanceledException)
            {
                // De server stopt toch; de stam stopt vanzelf zodra zijn invoer (de pijp van de server) sluit.
                _log.LogWarning("Jelly Leon werker: stop niet op tijd afgerond ({Soort}).", fout.GetType().Name);
            }
        }
    }

    public void Dispose()
    {
        // De container geeft dezelfde bewaker als IWerker, IHealthBron en zichzelf: één keer opruimen.
        if (Interlocked.Exchange(ref _opgeruimd, 1) == 0)
        {
            _stop.Cancel();
            _stop.Dispose();
        }
    }

    private static ProcessStartInfo StamOpdracht()
    {
        var info = new ProcessStartInfo(Interpreter)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            ArgumentList = { "-IB", "-m", "jl_werker", "stam" },
        };
        info.Environment.Clear();
        info.Environment["LC_ALL"] = "C";
        return info;
    }

    private static TimeSpan Verdubbel(TimeSpan wacht) => wacht * 2 < _maxWacht ? wacht * 2 : _maxWacht;

    private (string Stand, string Reden) Toestand()
    {
        lock (_slot)
        {
            // Zonder draaiende werker telt de voorwaarde van nu (een module aan of uit), niet die van de vorige ronde.
            return _proces is null && _stand == "afwezig" ? (_stand, Voorwaarde() ?? _reden) : (_stand, _reden);
        }
    }

    /// <summary>Waarom de werker nu niet mag starten (een vast woord), of null als hij mag.</summary>
    private string? Voorwaarde()
    {
        if (!_modules.Actief.Any(m => m.JobTypes.Count > 0))
        {
            return "geen_module_met_jobs";
        }

        try
        {
            _uid ??= _gebruiker();
        }
        catch (UnauthorizedAccessException)
        {
            return "gebruiker_ongeldig";
        }

        return _mapFout();
    }

    private void Zet(string stand, string reden)
    {
        lock (_slot)
        {
            _stand = stand;
            _reden = reden;
        }
    }

    private Task<JsonObject?> VraagAsync(string taak, CancellationToken annulering) =>
        VraagAsync(new JsonObject { ["taak"] = taak }, TimeSpan.FromSeconds(5), annulering);

    private async Task<JsonObject?> VraagAsync(JsonObject verzoek, TimeSpan wachttijd, CancellationToken annulering) =>
        _uid is { } uid ? await WerkerSocket.VraagAsync(_socket, verzoek, uid, wachttijd, annulering).ConfigureAwait(false) : null;

    private async Task<bool> SeinAsync(string taak, CancellationToken annulering)
    {
        var antwoord = await VraagAsync(taak, annulering).ConfigureAwait(false);
        if (antwoord?["stand"]?.GetValue<string>() is not ("gepauzeerd" or "klaar") || antwoord["groepen"] is null)
        {
            return false;
        }

        var pauze = taak == "pauzeer";
        lock (_slot)
        {
            // Het eerste moment van een lopende pauze: de planner herhaalt het sein elke tik, dat verschuift de latentie niet.
            if (pauze && _stand != "gepauzeerd")
            {
                _pauzeBevestigd = _klok.GetUtcNow();
            }

            if (_stand is "klaar" or "gepauzeerd")
            {
                (_stand, _reden) = pauze ? ("gepauzeerd", "pauze") : ("klaar", "ok");
            }
        }

        return antwoord["groepen"]!.GetValue<int>() > 0;
    }

    private async Task<bool> PingAsync(CancellationToken annulering)
    {
        if ((await VraagAsync("ping", annulering).ConfigureAwait(false))?["antwoord"]?.GetValue<string>() != "pong")
        {
            return false;
        }

        lock (_slot)
        {
            _laatstePing = _klok.GetUtcNow();
            (_stand, _reden) = _pauzeGewenst ? ("gepauzeerd", "pauze") : ("klaar", "ok");
        }

        return true;
    }

    private async Task SlaapAsync(TimeSpan duur, CancellationToken annulering)
    {
        try
        {
            await Task.Delay(duur, _klok, annulering).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task WachtOpEindeAsync(Process proces, TimeSpan duur, CancellationToken annulering)
    {
        using var tijd = CancellationTokenSource.CreateLinkedTokenSource(annulering);
        tijd.CancelAfter(duur);
        try
        {
            await proces.WaitForExitAsync(tijd.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task LusAsync(CancellationToken annulering)
    {
        var wacht = _minWacht;
        while (!annulering.IsCancellationRequested)
        {
            if (Voorwaarde() is { } reden)
            {
                Zet("afwezig", reden);
                await SlaapAsync(PingInterval, annulering).ConfigureAwait(false);
                continue;
            }

            Process? proces = null;
            try
            {
                proces = Process.Start(_opdracht());
            }
            catch (Exception fout) when (fout is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
            {
                _log.LogWarning("Jelly Leon werker: start mislukt ({Soort}).", fout.GetType().Name);
            }

            if (proces is null)
            {
                Zet("afwezig", "start_mislukt");
                await SlaapAsync(wacht, annulering).ConfigureAwait(false);
                wacht = Verdubbel(wacht);
                continue;
            }

            lock (_slot)
            {
                _proces = proces;
                (_stand, _reden) = ("start", "werker_start");
            }

            var gezien = false;
            var gevraagd = false;
            while (!proces.HasExited)
            {
                if (annulering.IsCancellationRequested || Voorwaarde() is not null)
                {
                    gevraagd = true;
                    await StopProcesAsync(proces).ConfigureAwait(false);
                    break;
                }

                if (await PingAsync(annulering).ConfigureAwait(false))
                {
                    if (!gezien)
                    {
                        // Eerste antwoord van deze werker: de wachttijd begint weer laag, en een gevraagde pauze geldt ook hier.
                        gezien = true;
                        wacht = _minWacht;
                        bool pauze;
                        lock (_slot)
                        {
                            pauze = _pauzeGewenst;
                        }

                        if (pauze)
                        {
                            await SeinAsync("pauzeer", annulering).ConfigureAwait(false);
                        }
                    }
                }
                else if (gezien)
                {
                    Zet("onbereikbaar", "ping_mislukt");
                }

                await WachtOpEindeAsync(proces, gezien ? PingInterval : TimeSpan.FromMilliseconds(250), annulering).ConfigureAwait(false);
            }

            var code = proces.HasExited ? proces.ExitCode : -1;
            lock (_slot)
            {
                _proces = null;
                (_stand, _reden) = ("afwezig", gevraagd ? "werker_gestopt" : "werker_herstart");
                _herstarts += gevraagd ? 0 : 1;
            }

            proces.Dispose();
            if (gevraagd)
            {
                continue;
            }

            _log.LogWarning("Jelly Leon werker: onverwacht gestopt (code {Code}); nieuwe start over {Wacht} ms.", code, (long)wacht.TotalMilliseconds);
            await SlaapAsync(wacht, annulering).ConfigureAwait(false);
            wacht = Verdubbel(wacht);
        }
    }

    /// <summary>Eerst netjes (de dienst stopt zijn tools: SIGTERM, na 5 s SIGKILL), daarna de hele procesboom hard.</summary>
    private async Task StopProcesAsync(Process proces)
    {
        await VraagAsync("stop", CancellationToken.None).ConfigureAwait(false);
        await WachtOpEindeAsync(proces, StopWacht, CancellationToken.None).ConfigureAwait(false);
        if (proces.HasExited)
        {
            return;
        }

        try
        {
            proces.Kill(entireProcessTree: true);
        }
        catch (Exception fout) when (fout is InvalidOperationException or AggregateException or Win32Exception or NotSupportedException)
        {
            _log.LogWarning("Jelly Leon werker: harde stop mislukt ({Soort}).", fout.GetType().Name);
        }

        await WachtOpEindeAsync(proces, TimeSpan.FromSeconds(5), CancellationToken.None).ConfigureAwait(false);
    }
}
