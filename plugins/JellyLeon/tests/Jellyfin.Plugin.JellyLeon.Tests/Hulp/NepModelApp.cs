using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.JellyLeon.Tests.Hulp;

/// <summary>
/// MOCK: een minimale HTTP-server op 127.0.0.1 met een vrije poort, voor de tests van <c>ModelAppVervoer</c> (S-P5-100). Elk verzoek
/// krijgt één antwoord en de verbinding gaat dicht. Bewaart de kop van elk verzoek (methode, pad en kopregels).
/// </summary>
internal sealed class NepModelApp : IDisposable
{
    private readonly TcpListener _luisteraar = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();

    public NepModelApp(Func<string, (int Status, string Koppen, string Inhoud)> antwoord)
    {
        _luisteraar.Start();
        Poort = ((IPEndPoint)_luisteraar.LocalEndpoint).Port;
        _ = Task.Run(() => LusAsync(antwoord));
    }

    public int Poort { get; }

    public ConcurrentQueue<string> Verzoeken { get; } = new();

    public void Dispose()
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        _stop.Cancel();
        _luisteraar.Stop();
    }

    private async Task LusAsync(Func<string, (int Status, string Koppen, string Inhoud)> antwoord)
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _luisteraar.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (Exception fout) when (fout is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }

            using (client)
            {
                try
                {
                    var stroom = client.GetStream();
                    var kop = new StringBuilder();
                    var buffer = new byte[1];
                    while (!kop.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await stroom.ReadAsync(buffer, _stop.Token).ConfigureAwait(false) == 1)
                    {
                        kop.Append((char)buffer[0]);
                    }

                    var tekst = kop.ToString();
                    var lengte = 0;
                    foreach (var regel in tekst.Split("\r\n"))
                    {
                        if (regel.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        {
                            lengte = int.Parse(regel[15..].Trim(), CultureInfo.InvariantCulture);
                        }
                    }

                    var lichaam = new byte[lengte];
                    var gelezen = 0;
                    while (gelezen < lengte)
                    {
                        gelezen += await stroom.ReadAsync(lichaam.AsMemory(gelezen), _stop.Token).ConfigureAwait(false);
                    }

                    Verzoeken.Enqueue(tekst + Encoding.UTF8.GetString(lichaam));
                    var (status, koppen, inhoud) = antwoord(tekst);
                    var bytes = Encoding.UTF8.GetBytes(inhoud);
                    var regels = string.Create(CultureInfo.InvariantCulture, $"HTTP/1.1 {status} X\r\nConnection: close\r\n")
                        + (koppen.Contains("Content-Length", StringComparison.Ordinal) ? string.Empty : "Content-Length: " + bytes.Length.ToString(CultureInfo.InvariantCulture) + "\r\n")
                        + koppen + "\r\n";
                    await stroom.WriteAsync(Encoding.ASCII.GetBytes(regels), _stop.Token).ConfigureAwait(false);
                    await stroom.WriteAsync(bytes, _stop.Token).ConfigureAwait(false);
                }
                catch (Exception fout) when (fout is System.IO.IOException or OperationCanceledException or SocketException)
                {
                    // De client brak af (bijvoorbeeld een te groot antwoord): volgende verbinding.
                }
            }
        }
    }
}
