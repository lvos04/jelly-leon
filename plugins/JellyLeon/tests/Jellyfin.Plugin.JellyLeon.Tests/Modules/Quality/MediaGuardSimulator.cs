using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules.Quality;

/// <summary>
/// Een MediaGuard-simulator achter de vervoersgrens van de viewerclient, met een loggende proxy: elk verzoek (methode en pad) komt in
/// <see cref="Verzoeken"/> te staan, zodat een test aan de kant van MediaGuard telt wat er echt binnenkwam (S-G3-15). Jelly Leon heeft zelf
/// geen netwerkclient (ADR-0032); de weg loopt via de Hub, en die staat hier als dit vervoer. Geen echte MediaGuard.
/// </summary>
internal sealed class MediaGuardSimulator : IMediaGuardVervoer
{
    public const string Merk = "Geheime-Titel-6617";

    /// <summary>Elk verboden veld met een eigen waarde, aanwezig in de ruwe antwoorden.</summary>
    public static readonly IReadOnlyList<string> Verboden = ["Uniek-sessions-6101", "Uniek-hold-reason-6102", "Uniek-actions-6103", "Uniek-tests-6104", "Uniek-encoder-running-6105"];

    public bool Beschikbaar { get; set; } = true;

    public ConcurrentQueue<string> Verzoeken { get; } = new();

    public string Rol { get; set; } = "viewer";

    public bool Noodstop { get; set; }

    /// <summary>Gets or sets een vaste statuscode voor elk verzoek (bijvoorbeeld 401, 429 of 302); 0 = normaal.</summary>
    public int Storing { get; set; }

    public TimeSpan? RetryAfter { get; set; }

    public int Aantal(Func<string, bool> filter) => Verzoeken.Count(filter);

    public Task<MgAntwoord> VraagAsync(MgRoute route, CancellationToken annulering)
    {
        Verzoeken.Enqueue(route.Methode + " " + route.Pad);
        if (Storing != 0)
        {
            return Task.FromResult(new MgAntwoord(Storing, Encoding.UTF8.GetBytes("{}"), RetryAfter));
        }

        var json = route.Id switch
        {
            "auth.me" => $$$"""{"role":"{{{Rol}}}","name":"{{{Merk}}}","key_id":"k1"}""",
            "app.status" => $$$"""{"version":"9","encoder":{"reachable":true,"running":[{"title":"{{{Verboden[4]}}}"}],"lanes":[{"lane":"gpu","running":1,"slots":1,"paused":false,"job":{"titel":"{{{Merk}}}"}}]}}""",
            "mediaserver.status" => $$$"""{"kind":"emby","connected":true,"hold":{"active":true,"reason":"{{{Verboden[1]}}}"},"sessions":[{"user":"{{{Verboden[0]}}}"}],"actions":["{{{Verboden[2]}}}"],"tests":"{{{Verboden[3]}}}"}""",
            "status" => "{\"emergency_stop\":{\"active\":" + (Noodstop ? "true" : "false") + "}}",
            _ when route.Id.StartsWith("encoding.jobs.", StringComparison.Ordinal) || route.Id == "events.recent" => "[]",
            _ => null,
        };
        return Task.FromResult(json is null ? new MgAntwoord(404, Encoding.UTF8.GetBytes("{}")) : new MgAntwoord(200, Encoding.UTF8.GetBytes(json)));
    }
}
