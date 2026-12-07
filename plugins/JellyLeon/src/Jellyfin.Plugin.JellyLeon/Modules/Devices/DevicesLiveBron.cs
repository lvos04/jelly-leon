using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Planner;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.Session;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>
/// De live-kant van de budgetbeslisser (B03-018 deel d): telt lopende live-transcodes via <c>ITranscodeManager</c>. Alleen
/// aantallen, alleen gelezen. Staat module Devices uit, dan is de bezetting onbekend (null) en gedraagt de beslisser zich
/// als "bezet". De sessies worden altijd gevolgd (alleen in het geheugen), zodat aanzetten midden in een sessie klopt.
/// </summary>
internal sealed class DevicesLiveBron : ILiveBron, IDisposable
{
    private readonly ISessionManager _sessies;
    private readonly ITranscodeManager _transcodes;
    private readonly IModuleSwitches _schakelaars;
    private readonly ConcurrentDictionary<string, string> _actief = new(StringComparer.Ordinal);

    public DevicesLiveBron(ISessionManager sessies, ITranscodeManager transcodes, IModuleSwitches schakelaars)
    {
        _sessies = sessies;
        _transcodes = transcodes;
        _schakelaars = schakelaars;
        _sessies.PlaybackStart += BijStart;
        _sessies.PlaybackStopped += BijStop;
    }

    public LiveBeeld? Lees()
    {
        if (!_schakelaars.IsAan(DevicesModule.ModuleSlug))
        {
            return null;
        }

        var sessies = _sessies.Sessions.ToDictionary(s => s.Id, StringComparer.Ordinal);
        int hardware = 0, software = 0;
        foreach (var (afspeel, sessieId) in _actief)
        {
            if (!sessies.TryGetValue(sessieId, out var sessie))
            {
                _actief.TryRemove(afspeel, out _);
                continue;
            }

            if (_transcodes.GetTranscodingJob(afspeel) is not { HasExited: false })
            {
                continue;
            }

            // Alleen audio of container omzetten (video direct) is geen GPU-werk. Een lopende job zonder gegevens telt veilig als CPU.
            var info = sessie.TranscodingInfo;
            if (info is { IsVideoDirect: true })
            {
                continue;
            }

            if (info is null || ServerSessies.IsSoftware(true, false, info.HardwareAccelerationType?.ToString()))
            {
                software++;
            }
            else
            {
                hardware++;
            }
        }

        return new LiveBeeld(hardware, software);
    }

    /// <summary>De job_keys (stam van het uitvoerpad) van de lopende transcodes volgens ITranscodeManager (laneplanner).</summary>
    public IEnumerable<string> LopendeSleutels()
    {
        foreach (var afspeel in _actief.Keys)
        {
            if (_transcodes.GetTranscodingJob(afspeel) is { HasExited: false, Path: { Length: > 0 } pad })
            {
                yield return System.IO.Path.GetFileNameWithoutExtension(pad);
            }
        }
    }

    /// <summary>De job_keys van de lopende transcodes van deze sessies (groepspauze, B03-025); alleen lezen.</summary>
    public IEnumerable<string> SleutelsVanSessies(IEnumerable<string> sessieIds)
    {
        var ids = sessieIds.ToHashSet(StringComparer.Ordinal);
        foreach (var (afspeel, sessie) in _actief)
        {
            if (ids.Contains(sessie) && _transcodes.GetTranscodingJob(afspeel) is { HasExited: false, Path: { Length: > 0 } pad })
            {
                yield return System.IO.Path.GetFileNameWithoutExtension(pad);
            }
        }
    }

    /// <summary>Het Dolby Vision-profiel van de bron van de lopende transcode met deze job_key; null als onbekend (laneplanner).</summary>
    public int? DvProfiel(string sleutel)
    {
        foreach (var afspeel in _actief.Keys)
        {
            if (_transcodes.GetTranscodingJob(afspeel) is { HasExited: false, Path: { Length: > 0 } pad } job
                && System.IO.Path.GetFileNameWithoutExtension(pad) == sleutel)
            {
                return job.MediaSource?.VideoStream?.DvProfile;
            }
        }

        return null;
    }

    public void Dispose()
    {
        _sessies.PlaybackStart -= BijStart;
        _sessies.PlaybackStopped -= BijStop;
    }

    private void BijStart(object? sender, PlaybackProgressEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.PlaySessionId) && e.Session?.Id is { Length: > 0 } sessie)
        {
            _actief[e.PlaySessionId] = sessie;
        }
    }

    private void BijStop(object? sender, PlaybackStopEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.PlaySessionId))
        {
            _actief.TryRemove(e.PlaySessionId, out _);
        }
    }
}
