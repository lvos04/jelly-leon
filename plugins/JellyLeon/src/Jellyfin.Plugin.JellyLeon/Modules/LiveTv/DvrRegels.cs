using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;

namespace Jellyfin.Plugin.JellyLeon.Modules.LiveTv;

/// <summary>Een opname zoals de planner hem kent.</summary>
internal sealed record Opname(string Id, string Titel, string Kanaal, string Tuner, DateTimeOffset Start, DateTimeOffset Eind, bool Transcode, string Status);

/// <summary>Een tuner met het aantal verschillende kanalen dat hij tegelijk aankan.</summary>
internal sealed record TunerInstelling(string Id, int MaxGelijktijdig, string? Url);

/// <summary>De beperking die een overlap veroorzaakt (vaste code, geen vrije tekst).</summary>
internal sealed record Beperking(string Code, string Tuner, int Max);

/// <summary>De uitkomst van de overlapcontrole vóór het plannen.</summary>
internal sealed record OverlapUitkomst(IReadOnlyList<Opname> Conflicten, IReadOnlyList<Beperking> Beperkingen)
{
    public bool Overlap => Beperkingen.Count > 0;
}

/// <summary>Overlapdetectie op beperkte tuner- en GPU-lanecapaciteit (pure functie, geen opslag).</summary>
internal static class DvrRegels
{
    /// <summary>Statussen die capaciteit bezetten.</summary>
    public static bool Bezet(string status) => status is "gepland" or "bezig";

    public static OverlapUitkomst ControleerOverlap(Opname nieuw, IEnumerable<Opname> bestaand, IReadOnlyList<TunerInstelling> tuners, int gpuSlots)
    {
        var tuner = tuners.FirstOrDefault(t => t.Id == nieuw.Tuner);
        var raakt = bestaand.Where(o => o.Id != nieuw.Id && Bezet(o.Status) && o.Start < nieuw.Eind && nieuw.Start < o.Eind).ToList();
        var beperkingen = new List<Beperking>();
        var conflicten = new HashSet<Opname>();

        // Capaciteit verandert alleen op een startmoment: toets elk startmoment binnen het venster van de nieuwe opname.
        var momenten = raakt.Select(o => o.Start).Where(s => s > nieuw.Start).Append(nieuw.Start).Distinct().ToList();
        foreach (var t in momenten)
        {
            var actief = raakt.Where(o => o.Start <= t && t < o.Eind).ToList();
            var opTuner = actief.Where(o => o.Tuner == nieuw.Tuner).ToList();
            var kanalen = opTuner.Select(o => o.Kanaal).Append(nieuw.Kanaal).Distinct().Count();
            if (tuner is not null && kanalen > tuner.MaxGelijktijdig && beperkingen.All(b => b.Code != "tuner_capacity"))
            {
                beperkingen.Add(new Beperking("tuner_capacity", tuner.Id, tuner.MaxGelijktijdig));
                conflicten.UnionWith(opTuner);
            }

            if (nieuw.Transcode)
            {
                var lanes = actief.Where(o => o.Transcode).ToList();
                if (lanes.Count + 1 > gpuSlots && beperkingen.All(b => b.Code != "gpu_lane_capacity"))
                {
                    beperkingen.Add(new Beperking("gpu_lane_capacity", nieuw.Tuner, gpuSlots));
                    conflicten.UnionWith(lanes);
                }
            }
        }

        return new OverlapUitkomst([.. conflicten.OrderBy(o => o.Start)], beperkingen);
    }

    /// <summary>
    /// Toetst een tuner- of gids-adres: alleen http(s), geen inloggegevens, geen loopback, link-local of onbepaald adres.
    /// De module haalt het adres nooit zelf op; dit voorkomt dat een bewaard adres later naar interne diensten wijst.
    /// shortcut: een hostnaam die naar een intern adres oplost wordt niet herkend (geen DNS); upgrade als de module zelf gaat ophalen.
    /// </summary>
    public static bool AdresToegestaan(string? adres)
    {
        if (string.IsNullOrEmpty(adres) || adres.Length > 300 || !Uri.TryCreate(adres, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https") || !string.IsNullOrEmpty(uri.UserInfo) || string.IsNullOrEmpty(uri.Host))
        {
            return false;
        }

        var host = uri.Host.Trim('[', ']');
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!IPAddress.TryParse(host, out var ip))
        {
            return true;
        }

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        var b = ip.GetAddressBytes();
        return !(IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.IsIPv6LinkLocal || ip.IsIPv6Multicast
            || (b.Length == 4 && (b[0] == 169 && b[1] == 254 || b[0] >= 224 || b[0] == 0)));
    }
}
