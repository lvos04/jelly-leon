using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Data.Queries;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using MediaBrowser.Controller.Devices;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// Leest sessiegebeurtenissen bij een ingeschakelde module. Ook na uitschakeling verloopt de bewaartermijn van
/// bestaande sessierijen. Een opslagfout bij het opruimen of registreren wordt gelogd. Leest alleen: de module weigert,
/// vertraagt of wijzigt nooit een afspeelstart. Eens per dag worden de apparaten met de server afgestemd.
/// </summary>
internal sealed class DevicesListener : IHostedService, IDisposable
{
    private readonly ISessionManager _sessies;
    private readonly DevicesModule _module;
    private readonly ModuleRegistry _modules;
    private readonly TimeProvider _klok;
    private readonly ILogger<DevicesListener> _log;
    private readonly ITranscodeManager? _transcodes;
    private readonly IDeviceManager? _apparaten;
    private readonly LanePlanner? _planner;
    private ITimer? _opruimer;
    private long _afgestemdOp = long.MinValue;

    public DevicesListener(ISessionManager sessies, DevicesModule module, ModuleRegistry modules, TimeProvider klok, ILogger<DevicesListener> log,
        ITranscodeManager? transcodes = null, IDeviceManager? apparaten = null, LanePlanner? planner = null)
    {
        _planner = planner;
        _sessies = sessies;
        _module = module;
        _modules = modules;
        _klok = klok;
        _log = log;
        _transcodes = transcodes;
        _apparaten = apparaten;
    }

    public static string Methode(PlayMethod? methode) => methode switch
    {
        PlayMethod.Transcode => "transcode",
        PlayMethod.DirectStream => "direct_stream",
        _ => "direct_play",
    };

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _sessies.PlaybackStart += BijStart;
        _sessies.PlaybackProgress += BijVoortgang;
        _sessies.PlaybackStopped += BijStop;
        _opruimer = _klok.CreateTimer(RuimOp, null, TimeSpan.Zero, TimeSpan.FromHours(1));
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _sessies.PlaybackStart -= BijStart;
        _sessies.PlaybackProgress -= BijVoortgang;
        _sessies.PlaybackStopped -= BijStop;
        if (Interlocked.Exchange(ref _opruimer, null) is { } timer)
        {
            await timer.DisposeAsync().ConfigureAwait(false);
        }
    }

    public void Dispose() => Interlocked.Exchange(ref _opruimer, null)?.Dispose();

    private void RuimOp(object? state)
    {
        try
        {
            var nu = _klok.GetUtcNow();
            _module.RuimVerlopenSessiesOp(nu);
            if (_apparaten is not null && _modules.IsAan(DevicesModule.ModuleSlug) && _module.HeeftOpslag && nu.ToUnixTimeSeconds() - _afgestemdOp >= 86400)
            {
                _afgestemdOp = nu.ToUnixTimeSeconds();
                var inactief = _module.StemAf(_apparaten.GetDevices(new DeviceQuery()).Items.Select(d => d.DeviceId), nu);
                if (_module.AfstemmingBevroren)
                {
                    _log.LogWarning("Jelly Leon Devices: apparaatafstemming bevroren door de stroomonderbreker.");
                }
                else if (inactief > 0)
                {
                    _log.LogInformation("Jelly Leon Devices: {Aantal} apparaten inactief na afstemming.", inactief);
                }
            }
        }
        catch (JlException fout)
        {
            _log.LogWarning("Jelly Leon Devices: verlopen sessies niet opgeruimd ({Code}).", fout.Code);
        }
    }

    private void BijStart(object? sender, PlaybackProgressEventArgs e)
    {
        if (!_modules.IsAan(DevicesModule.ModuleSlug) || e.Users is null || e.Users.Count == 0)
        {
            return;
        }

        try
        {
            var transcode = e.Session?.TranscodingInfo;
            var hardware = transcode is { IsVideoDirect: false, HardwareAccelerationType: not null }
                && !string.Equals(transcode.HardwareAccelerationType.ToString(), "none", StringComparison.OrdinalIgnoreCase);
            var nu = _klok.GetUtcNow();
            // S-G4-03: node (als rol) en werkklasse van de laneplanner via het uitvoerpad van de job (job_key).
            var pad = string.IsNullOrEmpty(e.PlaySessionId) ? null : _transcodes?.GetTranscodingJob(e.PlaySessionId)?.Path;
            var lane = pad is null ? null : _planner?.Toewijzing(System.IO.Path.GetFileNameWithoutExtension(pad));
            _module.RegistreerStart(e.Users.Select(u => u.Id), e.DeviceId ?? "onbekend", Sessie(e), Methode(e.Session?.PlayState?.PlayMethod), hardware, nu, lane);
            var waarneming = Neem(e);
            foreach (var gebruiker in e.Users)
            {
                _module.RegistreerWaarneming(gebruiker.Id, e.DeviceId ?? "onbekend", e.ClientName ?? "onbekend", e.Session?.ApplicationVersion ?? "onbekend",
                    Sessie(e), e.Item?.Id.ToString("N") ?? e.MediaInfo?.Id.ToString("N"), waarneming, nu, lane);
            }
        }
        catch (JlException fout)
        {
            _log.LogWarning("Jelly Leon Devices: sessiestart niet vastgelegd ({Code}).", fout.Code);
        }
    }

    private void BijStop(object? sender, PlaybackStopEventArgs e)
    {
        if (!_modules.IsAan(DevicesModule.ModuleSlug))
        {
            return;
        }

        try
        {
            _module.RegistreerStop(Sessie(e), _klok.GetUtcNow());
            _module.SluitWaarneming(Sessie(e), _klok.GetUtcNow());
        }
        catch (JlException fout)
        {
            _log.LogWarning("Jelly Leon Devices: sessie-einde niet vastgelegd ({Code}).", fout.Code);
        }
    }

    private void BijVoortgang(object? sender, PlaybackProgressEventArgs e)
    {
        if (!_modules.IsAan(DevicesModule.ModuleSlug) || e.Users is null || e.Users.Count == 0)
        {
            return;
        }

        try
        {
            _module.WerkWaarnemingBij(Sessie(e), Neem(e), _klok.GetUtcNow());
        }
        catch (JlException fout)
        {
            _log.LogWarning("Jelly Leon Devices: sessievoortgang niet vastgelegd ({Code}).", fout.Code);
        }
    }

    /// <summary>
    /// Leest PlayMethod, TranscodingInfo en de transcodejob (status, uitvoerpad, bron). Het uitvoerpad wordt alleen gelezen
    /// om te zien of de job loopt en nooit bewaard (F5.4.4: geen paden); de PID wordt niet gebruikt.
    /// </summary>
    internal Waarneming Neem(PlaybackProgressEventArgs e)
    {
        var info = e.Session?.TranscodingInfo;
        var methode = Methode(e.Session?.PlayState?.PlayMethod);
        var job = string.IsNullOrEmpty(e.PlaySessionId) ? null : _transcodes?.GetTranscodingJob(e.PlaySessionId);
        var loopt = job is { HasExited: false, Path.Length: > 0 };
        var dto = e.MediaInfo ?? e.Session?.NowPlayingItem;
        var bron = job?.MediaSource ?? dto?.MediaSources?.FirstOrDefault(m => m.Id == e.MediaSourceId);
        var staat = e.Session?.PlayState;
        var combinatie = Combinatie.Van(bron?.Container ?? dto?.Container, bron?.MediaStreams ?? dto?.MediaStreams, staat?.AudioStreamIndex, staat?.SubtitleStreamIndex);
        var versneller = info?.HardwareAccelerationType?.ToString().ToLowerInvariant();
        var hardware = methode == "transcode" && info is { IsVideoDirect: false } && versneller is not null and not "none";
        return new Waarneming(methode, combinatie, info is null ? string.Empty : Combinatie.Redenen(info.TranscodeReasons), hardware,
            methode == "transcode" ? versneller ?? "none" : null, methode != "transcode" || info is not { IsVideoDirect: false }, loopt,
            methode != "transcode" || info is not { IsAudioDirect: false }, methode == "transcode" ? info?.AudioChannels : null, info?.Bitrate is { } bps ? bps / 1000 : null);
    }

    private static string Sessie(PlaybackProgressEventArgs e) =>
        !string.IsNullOrEmpty(e.PlaySessionId) ? e.PlaySessionId : (e.Session?.Id ?? "onbekend") + ":" + (e.MediaSourceId ?? string.Empty);
}
