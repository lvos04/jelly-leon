using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.ModelApps;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Tests.Hulp;

/// <summary>
/// MOCK, GEEN ECHTE MOTOR: een nagebootste vertaalapp <c>mt</c> achter <see cref="IModelAppVervoer"/> (S-P5-102, S-P5-104). Niet getoetst
/// tegen de echte mt-app uit S-P5-103; dit bewijst alleen het gedrag van de plugin. Deterministisch: een vast woordenboek, de rest
/// blijft staan; <see cref="Vervalsing"/> maakt een kapot antwoord na.
/// </summary>
internal sealed class NepMt : IModelAppVervoer
{
    public const string ArtefactSha = "abababababababababababababababababababababababababababababababab";

    public const string Geheim = "nep-geheim-0123456789-XYZW";

    private static readonly Dictionary<string, string> _woorden = new(StringComparer.Ordinal)
    {
        ["Hello"] = "Hallo",
        ["world"] = "wereld",
        ["I"] = "Ik",
        ["am"] = "ben",
        ["going"] = "ga",
        ["home"] = "naar huis",
        ["the"] = "de",
        ["Where"] = "Waar",
        ["are"] = "zijn",
        ["you"] = "jij",
        ["Yes"] = "Ja",
        ["No"] = "Nee",
        ["door"] = "deur",
        ["closes"] = "sluit",
    };

    /// <summary>Gets or sets de stand: <c>ok</c>, <c>weg</c> (geen verbinding), <c>bezig</c> (503 met Retry-After 30) of <c>omleiding</c>.</summary>
    public string Stand { get; set; } = "ok";

    public string Licentie { get; set; } = "CC-BY-4.0";

    public string Sha { get; set; } = ArtefactSha;

    /// <summary>Gets or sets een bewerking op de vertaalde segmenten (kapotte motor nabootsen).</summary>
    public Action<JsonArray>? Vervalsing { get; set; }

    public ConcurrentQueue<ModelAppVerzoek> Verzoeken { get; } = new();

    public int Batches => Verzoeken.Count(v => v.Pad == "/translate/v1/batch");

    /// <summary>Gets or sets een wachtpunt vóór het antwoord op een vertaalbatch (BL2: een correctie tijdens een lopende vertaling).</summary>
    public Func<Task>? VoorBatch { get; set; }

    /// <summary>Gets or sets een wachtpunt vóór het antwoord op <c>/readyz</c> (N1: een hangende motor nabootsen).</summary>
    public Func<Task>? VoorStatus { get; set; }

    public async Task<ModelAppAntwoord> StuurAsync(ModelAppVerzoek verzoek, CancellationToken annulering)
    {
        Verzoeken.Enqueue(verzoek);
        if (verzoek.Pad == "/translate/v1/batch" && VoorBatch is { } wacht)
        {
            await wacht().ConfigureAwait(false);
        }

        if (verzoek.Pad == "/readyz" && VoorStatus is { } hang)
        {
            await hang().ConfigureAwait(false);
        }

        return Stand switch
        {
            "weg" => new ModelAppAntwoord(0, [], null, "onbereikbaar"),
            "bezig" => new ModelAppAntwoord(503, [], 30, null),
            "omleiding" => new ModelAppAntwoord(302, [], null, "doorverwijzing"),
            _ => Antwoord(verzoek),
        };
    }

    private ModelAppAntwoord Antwoord(ModelAppVerzoek verzoek)
    {
        if (verzoek.Pad == "/readyz")
        {
            return Json(200, new JsonObject { ["status"] = "ready" });
        }

        if (verzoek.Geheim != Geheim)
        {
            return Json(401, new JsonObject { ["code"] = "unauthorized" });
        }

        if (verzoek.Pad == "/translate/v1/models")
        {
            return Json(200, new JsonObject
            {
                ["models"] = new JsonArray(new JsonObject { ["id"] = "nep-en-nl", ["pair"] = "en-nl", ["revision"] = "r1", ["artifact_sha256"] = Sha, ["license"] = Licentie }),
            });
        }

        var invoer = JsonNode.Parse(verzoek.Json!)!.AsObject();
        var segmenten = invoer["segments"]!.AsArray();
        if (segmenten.Count > 512 || verzoek.Json!.Length > 1024 * 1024)
        {
            return Json(413, new JsonObject { ["code"] = "payload_too_large" });
        }

        var uit = new JsonArray(segmenten.Select(s => (JsonNode)new JsonObject
        {
            ["id"] = s!["id"]!.GetValue<string>(),
            ["text"] = string.Join(' ', s["text"]!.GetValue<string>().Split(' ').Select(Woord)),
        }).ToArray());
        Vervalsing?.Invoke(uit);
        return Json(200, new JsonObject { ["model_id"] = invoer["model_id"]!.GetValue<string>(), ["revision"] = "r1", ["segments"] = uit });
    }

    private static string Woord(string woord)
    {
        var kern = woord.TrimEnd('.', ',', '!', '?');
        return _woorden.GetValueOrDefault(kern, kern) + woord[kern.Length..];
    }

    private static ModelAppAntwoord Json(int status, JsonObject inhoud) => new(status, Encoding.UTF8.GetBytes(inhoud.ToJsonString()), null, null);
}

/// <summary>Vangt alle logregels (om te bewijzen dat een geheim nergens in een log komt).</summary>
internal sealed class LogVangerMt : ILoggerProvider, ILogger
{
    public ConcurrentQueue<string> Regels { get; } = new();

    public ILogger CreateLogger(string categoryName) => this;

    public void Dispose()
    {
    }

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Regels.Enqueue(formatter(state, exception) + (exception is null ? string.Empty : " " + exception) + " " + JsonSerializer.Serialize(state?.ToString()));
}
