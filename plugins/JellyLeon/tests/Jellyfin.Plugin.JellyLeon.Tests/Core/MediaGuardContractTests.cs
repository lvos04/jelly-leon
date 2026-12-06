using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Budget;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Core;

/// <summary>
/// S-G4-04 (B03-064): de viewerclient tegen de échte MediaGuard-image (geen eigen simulator, V-099). Draait alleen via
/// <c>tools/jelly-leon/e2e/mediaguard_contract.py</c>, die een wegwerpcontainer start, sleutels aanmaakt en ze als
/// omgevingsvariabelen doorgeeft (nooit getoond). Zonder die variabelen worden deze tests overgeslagen. Het HTTP-vervoer
/// staat alleen in de testassembly: de plugin zelf heeft geen vervoer, adres of sleutel (BG-04).
/// Fase <c>basis</c>: viewer, 401, 403 en operator; fase <c>429</c> apart, omdat MediaGuard na tien foute sleutels
/// elk verzoek van dit adres een tijd weigert.
/// </summary>
public sealed class MediaGuardContractTests : IDisposable
{
    private readonly Harnas _h = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string? Url => Environment.GetEnvironmentVariable("JL_MG_CONTRACT_URL");

    public void Dispose() => _h.Dispose();

    private static string Sleutel(string naam) =>
        Environment.GetEnvironmentVariable(naam) is { Length: > 0 } s ? s : throw new InvalidOperationException(naam + " ontbreekt");

    private static void AlleenInFase(string fase) =>
        Assert.SkipUnless(Url is not null && Environment.GetEnvironmentVariable("JL_MG_CONTRACT_FASE") == fase, "Alleen via mediaguard_contract.py (fase " + fase + ").");

    [Fact]
    public async Task Viewer_leest_alle_budgetroutes_van_de_echte_mediaguard()
    {
        AlleenInFase("basis");
        using var vervoer = new HttpVervoer(Url!, Sleutel("JL_MG_VIEWER_KEY"));
        using var client = new MediaGuardClient(vervoer, _h.Klok);

        await client.VerversAsync(Ct);

        Assert.Equal((MgStatus.Ok, "gemeten"), (client.Beeld.Status, client.Beeld.Reden));
        Assert.All(vervoer.Antwoorden, a => Assert.Equal(200, a.Status));
        Assert.Contains("GET /api/v1/encoding/resources", vervoer.Antwoorden.Select(a => a.Verzoek));
        Assert.Contains("GET /api/v1/encoding/capabilities", vervoer.Antwoorden.Select(a => a.Verzoek));
        Assert.Contains("GET /api/v1/mediaserver/status", vervoer.Antwoorden.Select(a => a.Verzoek));

        // V-046: de velden van de witte lijst bestaan echt in het antwoord van deze versie (geen stille null).
        var bronnen = client.Beeld.Bronnen!;
        Assert.NotNull(bronnen.EncoderBereikbaar);
        Assert.NotNull(bronnen.CpuPlekken);
        Assert.NotNull(bronnen.GpuPlekken);
        Assert.NotNull(client.Beeld.Mogelijkheden!.Beschikbaar);
        Assert.NotNull(client.Beeld.Mogelijkheden.GpuAan);
        Assert.NotNull(client.Beeld.ServerSoort);
        // 1.3.3 zonder gekoppelde mediaserver: connected is null; Jelly Leon maakt daar "onbekend" van, nooit "gekoppeld".
        if (client.Beeld.ServerVerbonden is null)
        {
            Assert.Equal("onbekend", BudgetBeslisser.Koppeling(client.Beeld));
        }
        Assert.NotEmpty(client.Beeld.Lanes);
        var koppel = await client.LeesAsync(MediaGuardWitteLijst.MediaserverStatus, Ct, MediaGuardWitteLijst.KoppelVelden);
        Assert.Subset(new HashSet<string>(["kind", "url", "connected", "hold"]), koppel!.Select(p => p.Key).ToHashSet());

        // Alleen lezen; niets dat op een sleutel lijkt in het beeld (V-094).
        Assert.All(vervoer.Antwoorden, a => Assert.StartsWith("GET /api/v1/", a.Verzoek, StringComparison.Ordinal));
        Assert.DoesNotContain("mgk_", JsonSerializer.Serialize(client.Beeld), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Een_ongeldige_sleutel_geeft_401_en_is_fail_closed()
    {
        AlleenInFase("basis");
        using var vervoer = new HttpVervoer(Url!, "mgk_" + new string('0', 40));
        using var client = new MediaGuardClient(vervoer, _h.Klok);

        await client.VerversAsync(Ct);

        Assert.Equal([401], vervoer.Antwoorden.Select(a => a.Status));
        Assert.Equal((MgStatus.Onbereikbaar, "sleutel_geweigerd"), (client.Beeld.Status, client.Beeld.Reden));
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
        await client.VerversAsync(Ct);
        Assert.Single(vervoer.Antwoorden); // tijdens de wachttijd geen enkele aanroep
    }

    /// <summary>
    /// Geen route van de witte lijst geeft een viewer een 403; daarom stuurt het testvervoer <c>app/status</c> hier naar een
    /// beheerroute die de echte MediaGuard een viewer weigert. Zo krijgt de client het echte 403-antwoord van deze versie.
    /// </summary>
    [Fact]
    public async Task Een_echte_403_is_fail_closed()
    {
        AlleenInFase("basis");
        using var vervoer = new HttpVervoer(Url!, Sleutel("JL_MG_VIEWER_KEY"), new() { ["app.status"] = "/api/v1/openapi.json" });
        using var client = new MediaGuardClient(vervoer, _h.Klok);

        await client.VerversAsync(Ct);

        Assert.Equal(403, vervoer.Antwoorden[^1].Status);
        Assert.Equal((MgStatus.Onbereikbaar, "sleutel_geweigerd"), (client.Beeld.Status, client.Beeld.Reden));
        var aantal = vervoer.Antwoorden.Count;
        _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
        await client.VerversAsync(Ct);
        Assert.Equal(aantal, vervoer.Antwoorden.Count);
    }

    /// <summary>(e) Een sleutel met een hogere rol dan viewer wordt geweigerd: alleen <c>auth/me</c>, niets bewaard.</summary>
    [Fact]
    public async Task Een_operatorsleutel_wordt_geweigerd_en_niets_bewaard()
    {
        AlleenInFase("basis");
        using var vervoer = new HttpVervoer(Url!, Sleutel("JL_MG_OPERATOR_KEY"));
        using var client = new MediaGuardClient(vervoer, _h.Klok);

        await client.VerversAsync(Ct);

        Assert.Equal((MgStatus.Geweigerd, "rol_niet_viewer"), (client.Beeld.Status, client.Beeld.Reden));
        Assert.Equal(["GET /api/v1/auth/me"], vervoer.Antwoorden.Select(a => a.Verzoek));
        Assert.Equal(200, vervoer.Antwoorden[0].Status);
        Assert.Null(client.Beeld.Bronnen);
        Assert.Null(client.Beeld.Mogelijkheden);
        Assert.Null(client.Beeld.ServerSoort);
        Assert.Empty(client.Beeld.Lanes);
    }

    /// <summary>V-042: na tien foute sleutels geeft MediaGuard 429 met Retry-After; de client wacht die tijd volledig af.</summary>
    [Fact]
    public async Task Na_tien_foute_sleutels_429_en_de_client_volgt_retry_after()
    {
        AlleenInFase("429");
        HttpVervoer? laatste = null;
        MediaGuardClient? client = null;
        try
        {
            for (var poging = 0; poging < 15 && laatste?.Antwoorden.LastOrDefault().Status != 429; poging++)
            {
                laatste?.Dispose();
                client?.Dispose();
                laatste = new HttpVervoer(Url!, "mgk_" + new string((char)('a' + poging), 40));
                client = new MediaGuardClient(laatste, _h.Klok);
                await client.VerversAsync(Ct);
            }

            var antwoord = laatste!.Antwoorden[^1];
            Assert.Equal(429, antwoord.Status);
            Assert.True(antwoord.RetryAfter is { TotalSeconds: > 1 and <= 301 }, "Retry-After ontbreekt of is onverwacht");
            Assert.Equal(MgStatus.Onbereikbaar, client!.Beeld.Status);

            // Tot het einde van Retry-After (op de klok van de client) geen enkele aanroep.
            var aantal = laatste.Antwoorden.Count;
            var einde = _h.Klok.Nu + antwoord.RetryAfter!.Value;
            while (_h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds) < einde)
            {
                _h.Klok.Nu = _h.Klok.Nu.AddSeconds(MediaGuardClient.PollSeconds);
                await client.VerversAsync(Ct);
            }

            Assert.Equal(aantal, laatste.Antwoorden.Count);
            _h.Klok.Nu = einde;
            await client.VerversAsync(Ct);
            Assert.Equal(aantal + 1, laatste.Antwoorden.Count); // daarna precies één nieuwe poging
        }
        finally
        {
            client?.Dispose();
            laatste?.Dispose();
        }
    }

    /// <summary>Alleen voor deze contracttest: HTTP met <c>X-Api-Key</c>, per route een optionele omleiding. Logt niets.</summary>
    private sealed class HttpVervoer : IMediaGuardVervoer, IDisposable
    {
        private readonly HttpClient _http;
        private readonly Dictionary<string, string> _omleiding;

        public HttpVervoer(string url, string sleutel, Dictionary<string, string>? omleiding = null)
        {
            _http = new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(10) };
            _http.DefaultRequestHeaders.Add("X-Api-Key", sleutel);
            _omleiding = omleiding ?? [];
        }

        public List<(string Verzoek, int Status, TimeSpan? RetryAfter)> Antwoorden { get; } = [];

        public bool Beschikbaar => true;

        public async Task<MgAntwoord> VraagAsync(MgRoute route, CancellationToken annulering)
        {
            if (route.Methode != "GET")
            {
                throw new InvalidOperationException("De contracttest doet alleen GET.");
            }

            using var antwoord = await _http.GetAsync(_omleiding.GetValueOrDefault(route.Id, route.Pad), annulering).ConfigureAwait(false);
            var body = await antwoord.Content.ReadAsByteArrayAsync(annulering).ConfigureAwait(false);
            var wacht = antwoord.Headers.RetryAfter?.Delta;
            lock (Antwoorden)
            {
                Antwoorden.Add(("GET " + route.Pad, (int)antwoord.StatusCode, wacht));
            }

            return new MgAntwoord((int)antwoord.StatusCode, body, wacht);
        }

        public void Dispose() => _http.Dispose();
    }
}
