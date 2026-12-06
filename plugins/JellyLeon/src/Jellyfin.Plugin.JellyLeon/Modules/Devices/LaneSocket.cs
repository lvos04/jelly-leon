using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Core.Werker;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>Eén geldig verzoek van de lanewrapper (BOUWPLAN F5.5.3).</summary>
/// <param name="JobKey">De sessie- of processleutel uit het uitvoerpad (live: stam voor spoelen/hervatten; batch: oudermap en stam met pid).</param>
/// <param name="Kind">live, batch of other.</param>
/// <param name="StandaardNode">De node die de server zelf in de regel zette.</param>
/// <param name="Werkklasse">needs.work_class (een WorkClass), of null als het verzoek geen geldige needs had.</param>
/// <param name="Av1">needs.av1_encode: de regel encodeert AV1.</param>
/// <param name="Tonemap">needs.tonemap: vpp, opencl of none.</param>
internal sealed record LaneVerzoek(string JobKey, string Kind, string StandaardNode, string? Werkklasse = null, bool Av1 = false, string Tonemap = "none");

/// <summary>
/// De socketdienst van de lanewrapper (B03-063, ADR-0049; transportklasse in <c>Regels.NetwerkKlassen</c>): een unix-socket
/// op <c>/run/jelly-leon/lane.sock</c>, nooit een adres of poort. Alleen een verbinding van de gebruiker van de server telt
/// (SO_PEERCRED); een andere uid krijgt geen antwoord. Per verbinding één JSON-regel heen (hooguit 4 KiB, binnen 1 s) en
/// één terug: <c>{"v":2,"node":…|null}</c> (node volgens <see cref="Lanenode"/>). Een misvormd verzoek krijgt geen antwoord; de wrapper geeft
/// dan na zijn time-out de ongewijzigde regel door. Start alleen als <c>/run/jelly-leon</c> veilig is (0700, eigen gebruiker).
/// </summary>
internal sealed class LaneSocket : IHostedService, IDisposable
{
    /// <summary>Het vaste pad, gelijk aan de constante in de wrapper.</summary>
    public const string Pad = JlPaths.RunWortel + "/lane.sock";

    internal const int MaxRegel = 4096;

    private static readonly TimeSpan _leestijd = TimeSpan.FromSeconds(1);

    private readonly ILogger<LaneSocket> _log;
    private readonly string _pad;
    private readonly Func<string?> _mapFout;
    private readonly Func<string> _gebruiker;
    private readonly Func<LaneVerzoek, string?> _keuze;
    private readonly CancellationTokenSource _stop = new();
    private readonly LanePlanner? _planner;
    private Socket? _luister;
    private Task? _lus;
    private string? _uid;

    public LaneSocket(ILogger<LaneSocket> log, LanePlanner planner)
        : this(log, Pad, () => JlPaths.RunMapFout(JlPaths.RunWortel), JlPaths.OpslagGebruiker, planner.Kies)
    {
        _planner = planner;
    }

    internal LaneSocket(ILogger<LaneSocket> log, string pad, Func<string?> mapFout, Func<string> gebruiker, Func<LaneVerzoek, string?> keuze)
    {
        _log = log;
        _pad = pad;
        _mapFout = mapFout;
        _gebruiker = gebruiker;
        _keuze = keuze;
    }

    /// <summary>Gets a value indicating whether de socket luistert.</summary>
    internal bool Luistert => _luister is not null;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_mapFout() is { } reden)
        {
            _log.LogInformation("Jelly Leon Devices: lanesocket niet gestart ({Reden}); transcodes gebruiken het apparaat van de server.", reden);
            return Task.CompletedTask;
        }

        Socket? socket = null;
        try
        {
            _uid = _gebruiker();
            JlPaths.VerwijderOudeSocket(_pad);
            socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Bind(new UnixDomainSocketEndPoint(_pad));
            JlPaths.ZetSocketRechten(_pad);
            // Een volle wachtrij geeft de wrapper EAGAIN (ongewijzigde regel); 128 vangt een golf gelijktijdige starts op.
            socket.Listen(128);
            _luister = socket;
            _planner?.SocketLuistert(true);
            _lus = Task.Run(() => LusAsync(socket, _stop.Token), CancellationToken.None);
        }
        catch (Exception fout) when (fout is SocketException or IOException or UnauthorizedAccessException or InvalidOperationException or PlatformNotSupportedException)
        {
            socket?.Dispose();
            _log.LogWarning("Jelly Leon Devices: lanesocket niet gestart ({Soort}); transcodes gebruiken het apparaat van de server.", fout.GetType().Name);
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _planner?.SocketLuistert(false);
        if (Interlocked.Exchange(ref _luister, null) is not { } socket)
        {
            return;
        }

        socket.Dispose();
        if (_lus is not null)
        {
            await _lus.ConfigureAwait(false);
        }

        try
        {
            JlPaths.VerwijderOudeSocket(_pad);
        }
        catch (Exception fout) when (fout is IOException or UnauthorizedAccessException)
        {
            _log.LogWarning("Jelly Leon Devices: lanesocket niet opgeruimd ({Soort}).", fout.GetType().Name);
        }
    }

    public void Dispose()
    {
        _luister?.Dispose();
        _stop.Dispose();
    }

    /// <summary>
    /// Een geldig verzoek of null: een JSON-object met <c>v</c> = 2 (geheel getal), <c>job_key</c> (1 tot 256 tekens),
    /// <c>kind</c> (live, batch, other) en <c>default_node</c> (een rendernode). <c>needs</c> telt alleen als geheel geldig
    /// (work_class, av1_encode, tonemap); onbekende velden (argv_digest, height) mogen.
    /// </summary>
    internal static LaneVerzoek? Ontleed(ReadOnlySpan<byte> regel)
    {
        try
        {
            var reader = new Utf8JsonReader(regel);
            using var doc = JsonDocument.ParseValue(ref reader);
            var o = doc.RootElement;
            if (o.ValueKind != JsonValueKind.Object
                || !o.TryGetProperty("v", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var versie) || versie != 2
                || !o.TryGetProperty("job_key", out var jobKey) || jobKey.ValueKind != JsonValueKind.String
                || !o.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String
                || !o.TryGetProperty("default_node", out var node) || node.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var sleutel = jobKey.GetString()!;
            var soort = kind.GetString()!;
            var standaard = node.GetString()!;
            if (sleutel.Length is not (> 0 and <= 256) || soort is not ("live" or "batch" or "other") || !Lanenode.IsRendernode(standaard))
            {
                return null;
            }

            // needs (S-G4-03) zijn alleen geldig als geheel; anders kiest de planner niets (upstreamgedrag, AV1-regel veilig).
            if (o.TryGetProperty("needs", out var needs) && needs.ValueKind == JsonValueKind.Object
                && needs.TryGetProperty("work_class", out var wk) && wk.ValueKind == JsonValueKind.String
                && BudgetBeslisser.Werkklassen.Contains(wk.GetString()!, StringComparer.Ordinal)
                && needs.TryGetProperty("av1_encode", out var av1) && av1.ValueKind is JsonValueKind.True or JsonValueKind.False
                && needs.TryGetProperty("tonemap", out var tm) && tm.ValueKind == JsonValueKind.String && tm.GetString() is "vpp" or "opencl" or "none")
            {
                return new LaneVerzoek(sleutel, soort, standaard, wk.GetString(), av1.GetBoolean(), tm.GetString()!);
            }

            return new LaneVerzoek(sleutel, soort, standaard);
        }
        catch (Exception fout) when (fout is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    internal static byte[] Antwoord(string? node)
    {
        var tekst = JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["v"] = 2, ["node"] = node });
        return [.. tekst, (byte)'\n'];
    }

    private async Task LusAsync(Socket luister, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            Socket verbinding;
            try
            {
                verbinding = await luister.AcceptAsync(stop).ConfigureAwait(false);
            }
            catch (Exception fout) when (fout is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException fout)
            {
                _log.LogWarning("Jelly Leon Devices: lanesocket accepteert niet ({Code}).", fout.SocketErrorCode);
                await Task.Delay(TimeSpan.FromMilliseconds(100), CancellationToken.None).ConfigureAwait(false);
                continue;
            }
#pragma warning disable CA1031 // Review S-G4-02 (R-TECH): een onverwachte fout mag de accept-lus niet stil stoppen.
            catch (Exception fout)
#pragma warning restore CA1031
            {
                _log.LogError(fout, "Jelly Leon Devices: onverwachte fout in de lanesocket; de lus gaat door.");
                await Task.Delay(TimeSpan.FromMilliseconds(100), CancellationToken.None).ConfigureAwait(false);
                continue;
            }

            _ = BehandelAsync(verbinding, stop);
        }
    }

    private async Task BehandelAsync(Socket verbinding, CancellationToken stop)
    {
        using (verbinding)
        {
            using var tijd = CancellationTokenSource.CreateLinkedTokenSource(stop);
            tijd.CancelAfter(_leestijd);
            try
            {
                // Negatief (a): een andere uid krijgt geen antwoord, ook geen foutmelding.
                if (WerkerSocket.PeerUid(verbinding) != _uid)
                {
                    return;
                }

                var buffer = new byte[MaxRegel];
                var gelezen = 0;
                int einde;
                while ((einde = Array.IndexOf(buffer, (byte)'\n', 0, gelezen)) < 0)
                {
                    if (gelezen == buffer.Length)
                    {
                        return;
                    }

                    var stuk = await verbinding.ReceiveAsync(buffer.AsMemory(gelezen), SocketFlags.None, tijd.Token).ConfigureAwait(false);
                    if (stuk == 0)
                    {
                        return;
                    }

                    gelezen += stuk;
                }

                if (Ontleed(buffer.AsSpan(0, einde)) is not { } verzoek)
                {
                    return;
                }

                var node = await KiesAsync(verzoek).ConfigureAwait(false);
                await verbinding.SendAsync(Antwoord(Lanenode.IsRendernode(node) ? node : null), SocketFlags.None, tijd.Token).ConfigureAwait(false);
            }
            catch (Exception fout) when (fout is SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // De wrapper heeft al opgehangen of de tijd is om: hij geeft de regel ongewijzigd door.
            }
#pragma warning disable CA1031 // Review S-G4-02 (R-TECH): geen stille fout; de wrapper geeft na zijn time-out ongewijzigd door.
            catch (Exception fout)
#pragma warning restore CA1031
            {
                _log.LogError(fout, "Jelly Leon Devices: verzoek van de lanewrapper niet afgehandeld.");
            }
        }
    }

    /// <summary>
    /// De planner buiten de accept-lus (Task.Yield) en afgeschermd: een fout van de planner wordt gelogd en geeft null
    /// (upstreamgedrag, negatief (c) van S-G4-03); afspelen hangt nooit van de planner af.
    /// </summary>
    private async Task<string?> KiesAsync(LaneVerzoek verzoek)
    {
        await Task.Yield();
        try
        {
            return _keuze(verzoek);
        }
#pragma warning disable CA1031 // Elke plannerfout betekent upstreamgedrag (review S-G4-02, R-VEILIG).
        catch (Exception fout)
#pragma warning restore CA1031
        {
            _log.LogError(fout, "Jelly Leon Devices: laneplanner faalde; de transcode gebruikt het apparaat van de server.");
            return null;
        }
    }
}
