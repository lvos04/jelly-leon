using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// S-G4-42 (B03-066 en B03-068, beheerpagina Apparaten): de leesroute met de DV-bevestigingen van MediaGuard. Alleen lezen via de
/// viewerclient; onbereikbaar of zonder weg is "onbekend", nooit een lege lijst; een gewone gebruiker krijgt 403.
/// </summary>
public sealed class DevicesBeheerPaginaTests : IDisposable
{
    private readonly Sim _mg = new();
    private readonly Harnas _h;

    public DevicesBeheerPaginaTests()
    {
        _h = new Harnas(extraDiensten: d => d.AddSingleton<IMediaGuardVervoer>(_mg));
        _h.Schakelaars.Zet("devices", true);
    }

    public void Dispose() => _h.Dispose();

    private Task Meet() => _h.Dienst<MediaGuardClient>().VerversAsync(CancellationToken.None);

    [Fact]
    public async Task GewoneGebruiker_Krijgt403_ZonderVerzoekNaarMediaGuard()
    {
        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), false, false);
        Assert.Equal(403, (await _h.Roep("devices.mediaguard_dv")).Status);
        Assert.Empty(_mg.Verzoeken);
    }

    [Fact]
    public async Task ZonderMeting_IsOnbekend_NooitEenLegeLijst()
    {
        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), true, false);
        var antwoord = await _h.Roep("devices.mediaguard_dv");
        Assert.Equal(200, antwoord.Status);
        Assert.Equal("onbekend", (string?)antwoord.Json!["status"]);
        Assert.Empty(antwoord.Json["items"]!.AsArray());
        Assert.DoesNotContain(_mg.Verzoeken, v => v.Contains("dolby-vision", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MediaGuardBereikbaar_GeeftAlleenDeKetenEnHetProfiel_ZonderNotitieOfNaam_EnAlleenMetGet()
    {
        await Meet();
        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), true, false);
        var antwoord = await _h.Roep("devices.mediaguard_dv");
        Assert.Equal("ok", (string?)antwoord.Json!["status"]);
        var keten = Assert.Single(antwoord.Json["items"]!.AsArray())!.AsObject();
        Assert.Equal(["client", "server", "container", "codec", "dv_profile"], keten.Select(p => p.Key));
        Assert.Equal(8, (int?)keten["dv_profile"]);
        Assert.DoesNotContain("Geheime notitie", antwoord.Json.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("beheerder-naam", antwoord.Json.ToJsonString(), StringComparison.Ordinal);
        // Teller van de testdubbel: niets anders dan GET naar MediaGuard (negatieve eis d).
        Assert.NotEmpty(_mg.Verzoeken);
        Assert.All(_mg.Verzoeken, v => Assert.StartsWith("GET ", v, StringComparison.Ordinal));
        Assert.Equal(0, _mg.Schrijvend);
    }

    [Fact]
    public async Task MediaGuardOnbereikbaar_IsOnbekend_EnGeeftGeenFout()
    {
        await Meet();
        _mg.Bereikbaar = false;
        _h.Sessies.Wie = new SessieIdentiteit(Guid.NewGuid(), true, false);
        var antwoord = await _h.Roep("devices.mediaguard_dv");
        Assert.Equal(200, antwoord.Status);
        Assert.Equal("onbekend", (string?)antwoord.Json!["status"]);
        Assert.Empty(antwoord.Json["items"]!.AsArray());
        Assert.Equal(0, _mg.Schrijvend);
    }

    private sealed class Sim : IMediaGuardVervoer
    {
        public bool Bereikbaar { get; set; } = true;

        public List<string> Verzoeken { get; } = [];

        public int Schrijvend { get; private set; }

        public bool Beschikbaar => true;

        public Task<MgAntwoord> VraagAsync(MgRoute route, CancellationToken annulering)
        {
            lock (Verzoeken)
            {
                Verzoeken.Add(route.Methode + " " + route.Pad);
                if (route.Methode != "GET")
                {
                    Schrijvend++;
                }
            }

            if (!Bereikbaar && route.Id == "dv.playback_confirmations")
            {
                return Task.FromException<MgAntwoord>(new IOException("verbinding geweigerd"));
            }

            var body = route.Id switch
            {
                "auth.me" => """{"role":"viewer"}""",
                "dv.playback_confirmations" => """[{"id":1,"client":"Android TV","server":"Jellyfin","container":"mkv","codec":"hevc","dv_profile":8,"note":"Geheime notitie","confirmed_by":"beheerder-naam","confirmed_at":"2026-12-01T10:00:00Z"}]""",
                _ => MgF6Antwoorden.Standaard(route) ?? """{}""",
            };
            return Task.FromResult(new MgAntwoord(200, Encoding.UTF8.GetBytes(body)));
        }
    }
}
