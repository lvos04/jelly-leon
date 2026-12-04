using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.JellyLeon.Core.Werker;

/// <summary>
/// De enige transportklasse van de plugin (ADR-0038, <c>Regels.NetwerkKlassen</c>): één vraag aan de analysewerker over
/// de unix-socket in <c>/run/jelly-leon</c>. Alleen een unix-socket (een pad, nooit een adres of poort): loopback, het
/// eigen serveradres en link-local zijn met deze klasse niet te bereiken. Berichten: 4 bytes lengte (big-endian) en JSON,
/// beide kanten hooguit 1 MiB. De andere kant moet dezelfde gebruiker zijn (SO_PEERCRED).
/// </summary>
internal static class WerkerSocket
{
    public const int MaxBericht = 1024 * 1024;

    private const int SolSocket = 1;

    private const int SoPeercred = 17;

    /// <summary>Stuurt <paramref name="verzoek"/> en geeft het antwoord; null bij elke fout (geen verbinding, andere gebruiker, te groot, ongeldig, te laat).</summary>
    public static async Task<JsonObject?> VraagAsync(string pad, JsonObject verzoek, string eigenUid, TimeSpan wachttijd, CancellationToken annulering)
    {
        using var tijd = CancellationTokenSource.CreateLinkedTokenSource(annulering);
        tijd.CancelAfter(wachttijd);
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(pad), tijd.Token).ConfigureAwait(false);
            if (PeerUid(socket) != eigenUid)
            {
                return null;
            }

            var inhoud = JsonSerializer.SerializeToUtf8Bytes(verzoek);
            if (inhoud.Length > MaxBericht)
            {
                return null;
            }

            var bericht = new byte[4 + inhoud.Length];
            BinaryPrimitives.WriteUInt32BigEndian(bericht, (uint)inhoud.Length);
            inhoud.CopyTo(bericht, 4);
            await socket.SendAsync(bericht, SocketFlags.None, tijd.Token).ConfigureAwait(false);

            var kop = new byte[4];
            if (!await LeesAsync(socket, kop, tijd.Token).ConfigureAwait(false))
            {
                return null;
            }

            var lengte = BinaryPrimitives.ReadUInt32BigEndian(kop);
            if (lengte > MaxBericht)
            {
                return null;
            }

            var antwoord = new byte[lengte];
            return await LeesAsync(socket, antwoord, tijd.Token).ConfigureAwait(false) ? JsonNode.Parse(antwoord) as JsonObject : null;
        }
        catch (Exception fout) when (fout is SocketException or OperationCanceledException or JsonException or ObjectDisposedException)
        {
            return null;
        }
    }

    /// <summary>De uid van de andere kant volgens de kernel (struct ucred: pid, uid, gid).</summary>
    internal static string? PeerUid(Socket socket)
    {
        var ucred = new byte[12];
        return socket.GetRawSocketOption(SolSocket, SoPeercred, ucred) == ucred.Length
            ? BitConverter.ToUInt32(ucred, 4).ToString(CultureInfo.InvariantCulture)
            : null;
    }

    private static async Task<bool> LeesAsync(Socket socket, byte[] doel, CancellationToken annulering)
    {
        var gelezen = 0;
        while (gelezen < doel.Length)
        {
            var stuk = await socket.ReceiveAsync(doel.AsMemory(gelezen), SocketFlags.None, annulering).ConfigureAwait(false);
            if (stuk == 0)
            {
                return false;
            }

            gelezen += stuk;
        }

        return true;
    }
}
