using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Extensions.Hosting;

namespace Jellyfin.Plugin.JellyLeon.Modules.LiveTv;

/// <summary>Wat de uitvoerder van een opname weet.</summary>
internal enum UitvoerSoort
{
    /// <summary>De uitvoerder kent de opname niet (bijvoorbeeld na een herstart).</summary>
    Onbekend,

    /// <summary>De opname loopt.</summary>
    Bezig,

    /// <summary>Klaar, met bestand en grootte.</summary>
    Klaar,

    /// <summary>Mislukt, met een vaste reden.</summary>
    Mislukt,
}

internal sealed record UitvoerStand(UitvoerSoort Soort, string? Bestand = null, long Bytes = 0, string? Reden = null);

/// <summary>
/// De naad naar de echte opname-uitvoering. <see cref="Start"/> moet idempotent zijn per opname-ID: een tweede aanroep voor dezelfde
/// opname start geen tweede opname. De standaard (<see cref="OnbekendeUitvoerder"/>) neemt zelf niets op; upstream Live TV doet dat.
/// </summary>
internal interface IOpnameUitvoerder
{
    void Start(string opnameId, string kanaal, string tuner, string uitvoerPad, DateTimeOffset eind);

    UitvoerStand Stand(string opnameId);

    void Stop(string opnameId);
}

internal sealed class OnbekendeUitvoerder : IOpnameUitvoerder
{
    public void Start(string opnameId, string kanaal, string tuner, string uitvoerPad, DateTimeOffset eind)
    {
    }

    public UitvoerStand Stand(string opnameId) => new(UitvoerSoort.Onbekend);

    public void Stop(string opnameId)
    {
    }
}

/// <summary>
/// De planner van de DVR-administratie: zet gepland → bezig op het starttijdstip, hervat na een herstart zonder dubbele of verloren opname
/// (compare-and-set per opname; een gemiste opname wordt zichtbaar <c>mislukt</c> met reden <c>gemist</c>) en ruimt verlopen eigen bestanden op.
/// </summary>
internal sealed class OpnamePlanner(LiveTvModule module, IOpnameUitvoerder uitvoerder, IModuleSwitches schakelaars, TimeProvider klok) : IHostedService, IDisposable
{
    /// <summary>Hoe lang na het einde een onbekende uitvoerder nog mag melden voordat de opname mislukt heet.</summary>
    public static readonly TimeSpan Coulance = TimeSpan.FromMinutes(10);

    private readonly HashSet<string> _hervat = [];
    private readonly Lock _slot = new();
    private Timer? _timer;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _timer = new Timer(_ => Tik(), null, TimeSpan.Zero, TimeSpan.FromSeconds(30));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Change(Timeout.Infinite, 0);
        return Task.CompletedTask;
    }

    public void Dispose() => _timer?.Dispose();

    public void Tik()
    {
        if (!schakelaars.IsAan(LiveTvModule.ModuleSlug))
        {
            return;
        }

        try
        {
            Verwerk(klok.GetUtcNow());
        }
        catch (Exception fout) when (fout is InvalidOperationException or System.IO.IOException)
        {
            // De volgende tik probeert opnieuw; opslagfouten stoppen de planner niet.
        }
    }

    /// <summary>Eén planningsronde op <paramref name="nu"/>; herhaald aanroepen verandert niets aan een opname die al verwerkt is.</summary>
    public void Verwerk(DateTimeOffset nu)
    {
        lock (_slot)
        {
            var d = module.LeesDvr().Waarde;
            foreach (var o in module.Lijst("gepland").Concat(module.Lijst("bezig")).OrderBy(o => o.Start))
            {
                if (o.Status == "gepland")
                {
                    if (o.Eind <= nu)
                    {
                        module.Zet(o.Id, "gepland", "mislukt", nu, "gemist");
                    }
                    else if (o.Start <= nu && d.OpnamePad is not null && module.Zet(o.Id, "gepland", "bezig", nu))
                    {
                        _hervat.Add(o.Id);
                        uitvoerder.Start(o.Id, o.Kanaal, o.Tuner, Opnamemap.BestandsPad(d.OpnamePad, o.Id), o.Eind);
                    }

                    continue;
                }

                var stand = uitvoerder.Stand(o.Id);
                switch (stand.Soort)
                {
                    case UitvoerSoort.Klaar:
                        Rond(o, d, stand, nu);
                        break;
                    case UitvoerSoort.Mislukt:
                        module.Zet(o.Id, "bezig", "mislukt", nu, stand.Reden ?? "uitvoering_mislukt");
                        break;
                    case UitvoerSoort.Onbekend when o.Eind + Coulance <= nu:
                        module.Zet(o.Id, "bezig", "mislukt", nu, "uitvoering_onbekend");
                        break;
                    case UitvoerSoort.Onbekend when o.Eind > nu && d.OpnamePad is not null && _hervat.Add(o.Id):
                        // Na een herstart: één keer opnieuw aanbieden; de uitvoerder start per ID hooguit één opname.
                        uitvoerder.Start(o.Id, o.Kanaal, o.Tuner, Opnamemap.BestandsPad(d.OpnamePad, o.Id), o.Eind);
                        break;
                }
            }
        }
    }

    private void Rond(Opname o, DvrInstellingen d, UitvoerStand stand, DateTimeOffset nu)
    {
        // Een bestand dat niet rechtstreeks in de eigen opnamemap staat, wordt nooit als resultaat aanvaard.
        var geldig = d.OpnamePad is not null && Opnamemap.Toets(d.OpnamePad, module.Mediamappen) == Opnamemap.Uitslag.Ok && stand.Bestand is not null
            && System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(stand.Bestand)) == System.IO.Path.GetFullPath(d.OpnamePad).TrimEnd(System.IO.Path.DirectorySeparatorChar);
        _ = geldig
            ? module.Zet(o.Id, "bezig", "voltooid", nu, null, System.IO.Path.GetFullPath(stand.Bestand!), stand.Bytes)
            : module.Zet(o.Id, "bezig", "mislukt", nu, "bestand_buiten_opnamemap");
    }

    /// <summary>Annuleert een geplande of lopende opname; waar als de status veranderde.</summary>
    public bool Annuleer(string id, DateTimeOffset nu)
    {
        lock (_slot)
        {
            if (module.Zet(id, "gepland", "gestopt", nu))
            {
                return true;
            }

            if (module.Zet(id, "bezig", "gestopt", nu))
            {
                uitvoerder.Stop(id);
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Ruimt verlopen voltooide opnames op: alleen het eigen bestand rechtstreeks in de opnamemap (nooit daarbuiten, nooit in een mediamap).
    /// Een geweigerd bestand blijft staan en telt als <c>refused</c>.
    /// </summary>
    public JsonObject RuimOp(DateTimeOffset nu)
    {
        var d = module.LeesDvr().Waarde;
        int verwijderd = 0, geweigerd = 0;
        if (d.OpnamePad is not null)
        {
            foreach (var (id, bestand) in module.Verlopen(nu, d.RetentieDagen))
            {
                var weg = bestand.Length == 0 || !System.IO.File.Exists(bestand) || Opnamemap.Verwijder(d.OpnamePad, bestand, module.Mediamappen);
                if (weg && module.Zet(id, "voltooid", "vervallen", nu, "retentie"))
                {
                    verwijderd++;
                }
                else if (!weg)
                {
                    geweigerd++;
                }
            }
        }

        return new JsonObject { ["expired"] = verwijderd, ["refused"] = geweigerd };
    }
}
