using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Core.Werker;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Tests.Core;

/// <summary>
/// De werkerbewaker (B03-018): start alleen met een module met jobs en een veilige socketmap, pingt, start opnieuw na een
/// einde, pauzeert over de socket en stopt de procesboom. De werker zelf is hier een nepproces (sh + sleep) met een
/// nepdienst op een echte unix-socket in deze test; de echte werker staat in tools/analysewerker en de herhaalproef.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class WerkerBewakerTests : IDisposable
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private readonly Harnas _h = new();
    private readonly string _map = Directory.CreateTempSubdirectory("jl-werker-").FullName;

    public void Dispose()
    {
        _h.Dispose();
        Directory.Delete(_map, true);
    }

    [Fact]
    public async Task Werker_ZonderModuleMetJobsStartNietsEnIsInOrde()
    {
        var starts = 0;
        using var bewaker = Bewaker(() => null, () => { starts++; return Nep(); });
        await bewaker.StartAsync(Ct);
        await Task.Delay(300, Ct);
        Assert.Equal(0, starts);
        Assert.False(bewaker.Klaar);
        Assert.Equal("afwezig", bewaker.Stand);
        Assert.Equal("geen_module_met_jobs", bewaker.Reden);
        var check = Assert.Single(bewaker.Checks(_h.Klok.Nu));
        Assert.Equal("healthy", (string?)check["status"]);
        Assert.False(check["detail"]!["nodig"]!.GetValue<bool>());
        await bewaker.StopAsync(Ct);
    }

    [Theory]
    [InlineData("run_map_ontbreekt")]
    [InlineData("run_map_eigenaar")]
    [InlineData("run_map_rechten")]
    public async Task Werker_OnveiligeSocketmapStartNietsEnDeCheckZegtWaarom(string reden)
    {
        _h.Schakelaars.Zet("quality", true);
        var starts = 0;
        using var bewaker = Bewaker(() => reden, () => { starts++; return Nep(); });
        await bewaker.StartAsync(Ct);
        await Task.Delay(300, Ct);
        Assert.Equal(0, starts);
        Assert.Equal(reden, bewaker.Reden);
        var check = Assert.Single(bewaker.Checks(_h.Klok.Nu));
        Assert.Equal("unknown", (string?)check["status"]);
        Assert.Equal(reden, (string?)check["detail"]!["reden"]);
        Assert.True(check["detail"]!["nodig"]!.GetValue<bool>());
        await bewaker.StopAsync(Ct);
    }

    [Fact]
    public void Werker_SocketmapMoetEenEigenMapMet0700Zijn()
    {
        var map = Path.Combine(_map, "run");
        Assert.Equal("run_map_ontbreekt", JlPaths.RunMapFout(map));
        Directory.CreateDirectory(map, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Assert.Null(JlPaths.RunMapFout(map));
        File.SetUnixFileMode(map, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
        Assert.Equal("run_map_rechten", JlPaths.RunMapFout(map));
        var koppeling = Path.Combine(_map, "koppeling");
        File.CreateSymbolicLink(koppeling, map);
        Assert.Equal("run_map_ongeldig", JlPaths.RunMapFout(koppeling));
        File.WriteAllText(Path.Combine(_map, "bestand"), string.Empty);
        Assert.Equal("run_map_ongeldig", JlPaths.RunMapFout(Path.Combine(_map, "bestand")));
        // Een map van een andere gebruiker (root); de tests draaien nooit als root (JlPaths eist dat al).
        Assert.Equal("run_map_eigenaar", JlPaths.RunMapFout("/proc"));
    }

    [Fact]
    public async Task Werker_StartPingtStartOpnieuwNaEenEindeEnStoptDeProcesboom()
    {
        _h.Schakelaars.Zet("quality", true);
        using var dienst = new NepDienst(Path.Combine(_map, "werker.sock"));
        var pidBestand = Path.Combine(_map, "pid");
        var starts = 0;
        using var bewaker = Bewaker(() => null, () => { Interlocked.Increment(ref starts); return Nep(pidBestand); }, dienst.Pad);
        await bewaker.StartAsync(Ct);
        await Wacht(() => bewaker.Klaar);
        Assert.Equal(1, starts);
        Assert.Equal("ok", bewaker.Reden);
        var check = Assert.Single(bewaker.Checks(_h.Klok.Nu));
        Assert.Equal("healthy", (string?)check["status"]);
        Assert.Equal(JlOutbox.Iso(_h.Klok.Nu), (string?)check["observed_at"]);

        // Een ping ouder dan 900 s is onbekend (contract §6.2), ook bij een draaiende werker.
        var ping = _h.Klok.Nu;
        _h.Klok.Nu = ping.AddSeconds(901);
        var connector = new ConnectorService(_h.Dienst<ModuleRegistry>(), _h.Dienst<JlOutbox>(), _h.Dienst<CoreDatabase>(), _h.Dienst<JlPaths>(), _h.Media, [bewaker]);
        var werker = Assert.Single(connector.Health(_h.Klok.Nu)["checks"]!.AsArray(), c => (string?)c!["name"] == "worker")!;
        Assert.Equal("unknown", (string?)werker["status"]);
        Assert.Equal("meting_verouderd", (string?)werker["detail"]!["reden"]);
        Assert.Equal(JlOutbox.Iso(ping), (string?)werker["observed_at"]);

        // De werker stopt hard: de bewaker start hem opnieuw (na 0,5 s) en telt dat.
        var eerste = await LeesPid(pidBestand);
        File.Delete(pidBestand);
        using (var p = Process.GetProcessById(eerste))
        {
            p.Kill();
        }

        await Wacht(() => Volatile.Read(ref starts) == 2 && bewaker.Klaar);
        Assert.Equal(1, bewaker.Herstarts);
        Assert.Equal(1, (int)Assert.Single(bewaker.Checks(_h.Klok.Nu))["detail"]!["herstarts"]!);
        var tweede = await LeesPid(pidBestand);
        Assert.NotEqual(eerste, tweede);

        // Stoppen: eerst de stopvraag over de socket, daarna (het nepproces luistert niet) de hele procesboom hard.
        await bewaker.StopAsync(Ct);
        Assert.Contains("stop", dienst.Taken);
        Assert.False(Bestaat(tweede));
        Assert.Equal("afwezig", bewaker.Stand);
        Assert.Equal(1, bewaker.Herstarts);
    }

    [Fact]
    public async Task Werker_PauzeEnHervatGaanOverDeSocketEnEenModuleUitStoptDeWerker()
    {
        _h.Schakelaars.Zet("quality", true);
        using var dienst = new NepDienst(Path.Combine(_map, "werker.sock"));
        var pidBestand = Path.Combine(_map, "pid");
        using var bewaker = Bewaker(() => null, () => Nep(pidBestand), dienst.Pad, TimeSpan.FromMilliseconds(200));
        Assert.False(await bewaker.PauzeerAsync(Ct)); // nog geen werker: niets te pauzeren, nooit een uitzondering
        Assert.Null(bewaker.PauzeBevestigdOp);
        await bewaker.HervatAsync(Ct);

        await bewaker.StartAsync(Ct);
        await Wacht(() => bewaker.Klaar);
        Assert.True(await bewaker.PauzeerAsync(Ct));
        Assert.Equal(_h.Klok.Nu, bewaker.PauzeBevestigdOp);
        Assert.Equal("gepauzeerd", bewaker.Stand);
        var eerste = bewaker.PauzeBevestigdOp;
        _h.Klok.Nu += TimeSpan.FromSeconds(2);
        Assert.True(await bewaker.PauzeerAsync(Ct)); // het herhaalde sein van de volgende tik
        Assert.Equal(eerste, bewaker.PauzeBevestigdOp);

        // Gepauzeerd telt als klaar voor de planner (S-G1-36): anders kwam er na een pauze nooit meer een hervat-sein.
        Assert.True(bewaker.Klaar);
        Assert.Equal("healthy", (string?)Assert.Single(bewaker.Checks(_h.Klok.Nu))["status"]);
        Assert.True(await bewaker.HervatAsync(Ct));
        Assert.Equal("klaar", bewaker.Stand);

        var pid = await LeesPid(pidBestand);
        _h.Schakelaars.Zet("quality", false);
        await Wacht(() => !Bestaat(pid), 20);
        await Wacht(() => bewaker.Reden == "geen_module_met_jobs"); // de lus werkt de stand bij net na het einde van het proces
        Assert.Equal(0, bewaker.Herstarts);
        await bewaker.StopAsync(Ct);
    }

    [Fact]
    public async Task Werker_SocketWeigertEenAndereGebruikerEnTeGroteBerichten()
    {
        using var dienst = new NepDienst(Path.Combine(_map, "werker.sock"));
        var uid = JlPaths.OpslagGebruiker();
        var ping = new JsonObject { ["taak"] = "ping" };
        Assert.Equal("pong", (string?)(await WerkerSocket.VraagAsync(dienst.Pad, ping, uid, TimeSpan.FromSeconds(5), Ct))!["antwoord"]);

        // De andere kant is niet dezelfde gebruiker: geen antwoord, ook niet als de dienst antwoordt.
        Assert.Null(await WerkerSocket.VraagAsync(dienst.Pad, ping, uid + "1", TimeSpan.FromSeconds(5), Ct));

        // Een verzoek groter dan 1 MiB gaat niet weg; een antwoord met een kop van 1 MiB + 1 wordt niet gelezen.
        var groot = new JsonObject { ["taak"] = new string('x', WerkerSocket.MaxBericht) };
        var voor = dienst.Taken.Count;
        Assert.Null(await WerkerSocket.VraagAsync(dienst.Pad, groot, uid, TimeSpan.FromSeconds(5), Ct));
        Assert.Equal(voor, dienst.Taken.Count);
        Assert.Null(await WerkerSocket.VraagAsync(dienst.Pad, new JsonObject { ["taak"] = "te_groot" }, uid, TimeSpan.FromSeconds(5), Ct));

        // Geen socket: null, geen uitzondering.
        Assert.Null(await WerkerSocket.VraagAsync(Path.Combine(_map, "geen.sock"), ping, uid, TimeSpan.FromSeconds(1), Ct));
    }

    private static ProcessStartInfo Nep(string? pidBestand = null)
    {
        var info = new ProcessStartInfo("/bin/sh") { UseShellExecute = false, RedirectStandardInput = true };
        info.ArgumentList.Add("-c");
        info.ArgumentList.Add("echo $$ > \"$1\"; exec sleep 600");
        info.ArgumentList.Add("nep");
        info.ArgumentList.Add(pidBestand ?? "/dev/null");
        return info;
    }

    private static bool Bestaat(int pid)
    {
        // Ook een zombie telt als weg: de bewaker heeft hem dan al als kind laten eindigen.
        var stat = "/proc/" + pid + "/stat";
        return File.Exists(stat) && File.ReadAllText(stat).Split(')')[^1].Trim()[0] != 'Z';
    }

    private static async Task<int> LeesPid(string pad)
    {
        await Wacht(() => File.Exists(pad) && File.ReadAllText(pad).EndsWith('\n'));
        return int.Parse((await File.ReadAllTextAsync(pad, Ct)).Trim(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task Wacht(Func<bool> voorwaarde, int seconden = 10)
    {
        var tot = DateTime.UtcNow.AddSeconds(seconden);
        while (!voorwaarde())
        {
            Assert.True(DateTime.UtcNow < tot, "voorwaarde niet op tijd bereikt");
            await Task.Delay(50, Ct);
        }
    }

    private WerkerBewaker Bewaker(Func<string?> mapFout, Func<ProcessStartInfo> opdracht, string? socket = null, TimeSpan? ping = null) =>
        new(_h.Dienst<ModuleRegistry>(), _h.Klok, NullLogger<WerkerBewaker>.Instance, socket ?? Path.Combine(_map, "geen.sock"), mapFout, opdracht, JlPaths.OpslagGebruiker)
        {
            PingInterval = ping ?? TimeSpan.FromSeconds(60),
            StopWacht = TimeSpan.FromSeconds(1),
        };

    /// <summary>Een nepdienst op een unix-socket met hetzelfde berichtformaat als de werker (4 bytes lengte, JSON).</summary>
    private sealed class NepDienst : IDisposable
    {
        private readonly Socket _luister = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        private readonly CancellationTokenSource _stop = new();

        public NepDienst(string pad)
        {
            Pad = pad;
            _luister.Bind(new UnixDomainSocketEndPoint(pad));
            _luister.Listen(16);
            _ = Task.Run(LusAsync);
        }

        public string Pad { get; }

        public ConcurrentQueue<string> Taken { get; } = new();

        public void Dispose()
        {
            _stop.Cancel();
            _luister.Dispose();
            _stop.Dispose();
        }

        private async Task LusAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                Socket verbinding;
                try
                {
                    verbinding = await _luister.AcceptAsync(_stop.Token);
                }
                catch (Exception fout) when (fout is OperationCanceledException or SocketException or ObjectDisposedException)
                {
                    return;
                }

                using (verbinding)
                {
                    try
                    {
                        var kop = new byte[4];
                        await verbinding.ReceiveAsync(kop, SocketFlags.None);
                        var inhoud = new byte[BinaryPrimitives.ReadUInt32BigEndian(kop)];
                        for (var gelezen = 0; gelezen < inhoud.Length;)
                        {
                            gelezen += await verbinding.ReceiveAsync(inhoud.AsMemory(gelezen), SocketFlags.None);
                        }

                        var taak = (string?)JsonNode.Parse(inhoud)!["taak"] ?? string.Empty;
                        Taken.Enqueue(taak);
                        var antwoord = taak switch
                        {
                            "ping" => "{\"antwoord\":\"pong\"}",
                            "pauzeer" => "{\"stand\":\"gepauzeerd\",\"groepen\":1}",
                            "hervat" => "{\"stand\":\"klaar\",\"groepen\":1}",
                            "stop" => "{\"stand\":\"stopt\"}",
                            _ => null,
                        };
                        var uit = antwoord is null ? [] : Encoding.UTF8.GetBytes(antwoord);
                        var bericht = new byte[4 + uit.Length];
                        BinaryPrimitives.WriteUInt32BigEndian(bericht, antwoord is null ? (uint)WerkerSocket.MaxBericht + 1 : (uint)uit.Length);
                        uit.CopyTo(bericht, 4);
                        await verbinding.SendAsync(bericht, SocketFlags.None);
                    }
                    catch (Exception fout) when (fout is SocketException or System.Text.Json.JsonException)
                    {
                        // De klant sloot zonder (geldig) bericht, zoals na een geweigerde controle.
                    }
                }
            }
        }
    }
}
