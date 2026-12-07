using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Api;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Hub;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Core;

/// <summary>
/// S-G4-19 (C1.3-JL-06/07/08, ADR-0051): somt alle geregistreerde routes en alle eventnamen van de plugin op en houdt ze
/// tegen de contractregels en de eventtabel van ADR-0051. Een latere module met een eventnaam buiten de tabel of een
/// route zonder grens laat deze tests falen.
/// </summary>
public sealed class ContractOpsommingTests : IDisposable
{
    private static readonly string[] _probleem = ["failed", "crashed", "down", "degraded", "stalled", "blocked", "rejected", "saturated", "conflict"];
    private static readonly string[] _herstel = ["recovered", "succeeded", "resolved", "restored"];
    private static readonly string[] _vasteBronnen = ["core", "outbox", "gepland"];
    private readonly Harnas _h = new();

    public void Dispose() => _h.Dispose();

    internal sealed record Rij(string Naam, string Bron, string Werkwoord, string Klasse, string Besluit);

    private static string Uitvoer(string naam) => Path.Combine(AppContext.BaseDirectory, naam);

    internal static List<Rij> AdrTabel() =>
        File.ReadLines(Uitvoer("ADR-0051.md"))
            .Where(r => r.StartsWith("| `", StringComparison.Ordinal))
            .Select(r => r.Split('|').Select(d => d.Trim()).ToArray())
            .Select(d => new Rij(d[1].Trim('`'), d[2], d[3], d[4], d[6]))
            .ToList();

    private static Dictionary<string, string> PluginBron() =>
        Directory.EnumerateFiles(Uitvoer("PluginBron"), "*.cs.txt", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(Uitvoer("PluginBron"), f), File.ReadAllText, StringComparer.Ordinal);

    internal static HashSet<string> NamenInBron(IEnumerable<string> bronnen) =>
        bronnen.SelectMany(b => Regex.Matches(b, "\"((?:media|app|service)\\.[a-z0-9_]+\\.[a-z0-9_]+)\"").Select(m => m.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);

    private Dictionary<string, IReadOnlyList<string>> PerModule() =>
        _h.Dienst<ModuleRegistry>().Alle.ToDictionary(m => m.Slug, m => m.EventTypes, StringComparer.Ordinal);

    private static string Klasse(string werkwoord) =>
        _probleem.Contains(werkwoord) ? "probleem" : _herstel.Contains(werkwoord) ? "herstel" : "informatie";

    /// <summary>Alle afwijkingen tussen de ADR-tabel, de gedeclareerde module-events en de eventnamen in de bron.</summary>
    internal static List<string> Afwijkingen(IReadOnlyList<Rij> tabel, IReadOnlyDictionary<string, IReadOnlyList<string>> perModule, IEnumerable<string> inBron)
    {
        var uit = new List<string>();
        foreach (var dubbel in tabel.GroupBy(r => r.Naam, StringComparer.Ordinal).Where(g => g.Count() > 1))
        {
            uit.Add($"{dubbel.Key}: staat meer dan eens in de tabel");
        }

        foreach (var rij in tabel)
        {
            var delen = rij.Naam.Split('.');
            if (!Regex.IsMatch(rij.Naam, @"\A[a-z0-9_]+\.[a-z0-9_]+\.[a-z0-9_]+\z") || rij.Naam.Length > 128)
            {
                uit.Add($"{rij.Naam}: geen geldige naam met drie segmenten (§7)");
                continue;
            }

            if (rij.Werkwoord != delen[2] || rij.Klasse != Klasse(delen[2]))
            {
                uit.Add($"{rij.Naam}: werkwoord of klasse klopt niet met §7 ({delen[2]} is {Klasse(delen[2])})");
            }

            if (rij.Besluit != "houden")
            {
                uit.Add($"{rij.Naam}: besluit '{rij.Besluit}' (een hernoeming is een contractwijziging voor de Hub)");
            }

            if (!perModule.ContainsKey(rij.Bron) && !_vasteBronnen.Contains(rij.Bron))
            {
                uit.Add($"{rij.Naam}: onbekende bron '{rij.Bron}'");
            }
        }

        foreach (var (slug, events) in perModule)
        {
            var inTabel = tabel.Where(r => r.Bron == slug).Select(r => r.Naam).ToHashSet(StringComparer.Ordinal);
            uit.AddRange(events.Where(e => !inTabel.Contains(e)).Select(e => $"{e}: module {slug} declareert een eventnaam die niet in ADR-0051 staat"));
            uit.AddRange(inTabel.Where(e => !events.Contains(e)).Select(e => $"{e}: ADR-0051 noemt bron {slug}, maar die module declareert hem niet"));
        }

        var gebouwd = tabel.Where(r => r.Bron != "gepland").Select(r => r.Naam).ToHashSet(StringComparer.Ordinal);
        var bron = inBron.ToHashSet(StringComparer.Ordinal);
        uit.AddRange(bron.Where(n => !gebouwd.Contains(n)).Select(n => $"{n}: eventnaam in de pluginbron die niet als gebouwd in ADR-0051 staat"));
        uit.AddRange(gebouwd.Where(n => !bron.Contains(n)).Select(n => $"{n}: staat als gebouwd in ADR-0051 maar komt niet in de pluginbron voor"));
        return uit;
    }

    [Fact]
    public void Eventnamen_AlleNamenVanDePluginStaanInDeAdrTabel()
    {
        var tabel = AdrTabel();
        Assert.True(tabel.Count >= 50, "De eventtabel van ADR-0051 is niet gevonden of onvolledig ingelezen.");
        var bron = NamenInBron(PluginBron().Values);
        Assert.Contains("media.storage.read_failed", bron);
        Assert.Empty(Afwijkingen(tabel, PerModule(), bron));
    }

    [Fact]
    public void Eventnamen_EenNaamBuitenDeTabelLaatDeControleFalen()
    {
        var tabel = AdrTabel();
        var modules = PerModule();
        var bron = NamenInBron(PluginBron().Values);

        // Negatief (b): een nieuwe naam in de bron, ook de vervallen media.transcode.rejected, valt op.
        foreach (var nieuw in new[] { "media.nieuw.gestart", "media.transcode.rejected", "service.hub_link.linked" })
        {
            var gevonden = Afwijkingen(tabel, modules, NamenInBron([.. bron.Select(n => "\"" + n + "\""), "x = \"" + nieuw + "\";"]));
            Assert.Contains(gevonden, a => a.StartsWith(nieuw + ":", StringComparison.Ordinal));
        }

        // Een module die een extra naam declareert.
        var meer = modules.ToDictionary(p => p.Key, p => p.Key == "devices" ? (IReadOnlyList<string>)[.. p.Value, "media.device.gestart"] : p.Value, StringComparer.Ordinal);
        Assert.Contains(Afwijkingen(tabel, meer, bron), a => a.StartsWith("media.device.gestart:", StringComparison.Ordinal));

        // Een verkeerd ingedeelde of hernoemde rij.
        var fout = tabel.Select(r => r.Naam == "media.gpu_lane.saturated" ? r with { Klasse = "informatie" } : r).ToList();
        Assert.Contains(Afwijkingen(fout, modules, bron), a => a.StartsWith("media.gpu_lane.saturated:", StringComparison.Ordinal));
        var hernoemd = tabel.Select(r => r.Naam == "media.watchgroup.blocked" ? r with { Besluit = "hernoemen" } : r).ToList();
        Assert.NotEmpty(Afwijkingen(hernoemd, modules, bron));
    }

    [Fact]
    public void Routes_ElkeGeregistreerdeRouteHoudtZichAanDeContractregels()
    {
        string[] connectorMutaties = ["connector.propose", "connector.apply", "connector.rollback"];
        foreach (var route in RouteTable.Alle)
        {
            var connector = route.Pad.StartsWith("/connector/v1/", StringComparison.Ordinal);
            Assert.True(connector || route.Pad.StartsWith("/media/v1/", StringComparison.Ordinal), route.Id);
            Assert.True(route.MaxBytes is > 0 and <= Fouten.MaxBodyBytes, route.Id + ": grens buiten (0, 1 MiB]");
            Assert.True(connector == (route.Auth == JlAuth.Hub), route.Id + ": alleen de connector is voor de Hub, en de connector alleen voor de Hub");
            Assert.True(!connector || route.Methode == "GET" || connectorMutaties.Contains(route.Id), route.Id + ": de connector muteert niets");
        }

        // Elke MVC-actie van de plugin loopt via [JlRoute] met dezelfde grens, behalve het vaste versieantwoord zonder body.
        var acties = typeof(Plugin).Assembly.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
            .ToList();
        Assert.Equal(RouteTable.Alle.Count + 1, acties.Count);
        foreach (var actie in acties)
        {
            var jl = actie.GetCustomAttribute<JlRouteAttribute>();
            if (jl is null)
            {
                Assert.Equal(typeof(JellyLeonVersionController), actie.DeclaringType);
                Assert.Equal(["GET"], actie.GetCustomAttribute<HttpMethodAttribute>()!.HttpMethods);
                Assert.Empty(actie.GetParameters());
                continue;
            }

            Assert.Equal(RouteTable.Zoek(jl.Id).MaxBytes, ((IRequestSizeLimitMetadata)jl).MaxRequestBodySize);
        }

        // De ene foutcatalogus: alleen Fouten.cs (en PluginOpslag.Fout met catalogcodes) maakt een JlException.
        var bron = PluginBron();
        Assert.Equal(
            [Path.Combine("Core", "Errors", "Fouten.cs.txt"), Path.Combine("Core", "PluginOpslag.cs.txt")],
            bron.Where(b => b.Value.Contains("new JlException(", StringComparison.Ordinal)).Select(b => b.Key).Order(StringComparer.Ordinal));
        Assert.Contains("item_in_playback", Fouten.Catalogus.Keys);
        Assert.Equal((423, "item_in_playback"), (Fouten.ItemWordtAfgespeeld().Status, Fouten.ItemWordtAfgespeeld().Code));

        // Events alleen via poll: de plugin kent geen push naar de inbox van de Hub.
        Assert.DoesNotContain(bron, b => b.Value.Contains("events/inbox", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TeGrootVerzoek_Geeft413EnWordtNietVerwerkt()
    {
        // Negatief (a): een geldige pin-opdracht met opvulling tot boven 1 MiB pint niets, met en zonder lengte.
        var body = new JsonObject
        {
            ["keyset"] = _h.Hub.Keyset(),
            ["fingerprint"] = _h.Hub.Sleutels().Vingerafdruk,
            ["service_id"] = _h.Hub.ServiceId,
        }.ToJsonString();
        var groot = Encoding.UTF8.GetBytes(body + new string(' ', Fouten.MaxBodyBytes));
        foreach (var chunked in new[] { false, true })
        {
            var antwoord = await _h.Roep("hublink.put", kop: ["Idempotency-Key: " + Guid.NewGuid()], ruw: groot, chunked: chunked);
            Assert.Equal((413, "payload_too_large"), (antwoord.Status, antwoord.Code));
            Assert.Equal(Fouten.MaxBodyBytes, (int?)antwoord.Json!["details"]!["max_bytes"]);
            Assert.Null(_h.Dienst<HubPin>().Huidig);
            Assert.False(File.Exists(Path.Combine(_h.Dienst<JlPaths>().SecretsDir, "hub-pin.json")));
        }

        // Tegenproef: dezelfde opdracht binnen de grens wordt wel verwerkt.
        var goed = await _h.Roep("hublink.put", body, ["Idempotency-Key: " + Guid.NewGuid()]);
        Assert.Equal(200, goed.Status);
        Assert.Equal(_h.Hub.ServiceId, _h.Dienst<HubPin>().Huidig!.ServiceId);
    }

    [Fact]
    public async Task Pinnen_VingerafdrukTeltElkePolicysleutelEnServiceIdIsVerplicht()
    {
        // Testvectoren van contract §4.5: één jwt-sleutel en twee policy-sleutels geven HN69-2PHK-XV2D-X85W.
        static JsonObject Jwk(string x, string kid) => new() { ["kty"] = "OKP", ["crv"] = "Ed25519", ["x"] = x, ["kid"] = kid };
        var keyset = new JsonObject
        {
            ["jwks"] = new JsonObject { ["keys"] = new JsonArray(Jwk("11qYAYKxCrfVS_7TyWQHOg7hcvPapiMlrwIaaPcHURo", "jwt-1")) },
            ["policy_public_keys"] = new JsonArray(
                Jwk("A6EHv_POEL4dcN0Y50vAmWfk1jCbpQ1fHdyGZBJVMbg", "policy-1"),
                Jwk("Kay64UG8yvCyLhqU000LxzYeUm0L_hLIl5S8kyKWbdc", "policy-2")),
        };
        string Body(string vingerafdruk, string? serviceId)
        {
            var o = new JsonObject { ["keyset"] = keyset.DeepClone(), ["fingerprint"] = vingerafdruk };
            if (serviceId is not null)
            {
                o["service_id"] = serviceId;
            }

            return o.ToJsonString();
        }

        string[] Kop() => ["Idempotency-Key: " + Guid.NewGuid()];

        // De vingerafdruk van alleen de eerste policy-sleutel (MEGG-…) past niet bij een set met twee.
        var deel = await _h.Roep("hublink.put", Body("MEGG-8GFG-2E4Y-K2RQ", _h.Hub.ServiceId), Kop());
        Assert.Equal(("validation_error", "vingerafdruk_klopt_niet"), (deel.Code, (string?)deel.Json!["details"]!["fouten"]![0]!["code"]));

        var zonderServiceId = await _h.Roep("hublink.put", Body("HN69-2PHK-XV2D-X85W", null), Kop());
        Assert.Equal(("service_id", "verplicht"), ((string?)zonderServiceId.Json!["details"]!["fouten"]![0]!["veld"], (string?)zonderServiceId.Json["details"]!["fouten"]![0]!["code"]));
        Assert.Null(_h.Dienst<HubPin>().Huidig);

        var goed = await _h.Roep("hublink.put", Body("HN69-2PHK-XV2D-X85W", _h.Hub.ServiceId), Kop());
        Assert.Equal(200, goed.Status);
        Assert.Equal(("HN69-2PHK-XV2D-X85W", _h.Hub.ServiceId), (_h.Dienst<HubPin>().Huidig!.Sleutels.Vingerafdruk, _h.Dienst<HubPin>().Huidig!.ServiceId));
    }

    [Fact]
    public async Task DienstJwt_MetVerkeerdeServiceIdWordtGeweigerdEnKindWint()
    {
        _h.Koppel();
        Assert.Equal(200, (await _h.RoepHub("connector.health", _h.Hub.DienstToken(_h.Klok.Nu))).Status);

        // Negatief (c): een dienst-JWT van een andere registratie, zonder service_id, of met aud als lijst.
        string Dienst(Action<JsonObject> wijzig) => _h.Hub.Token(_h.Klok.Nu, "service", (_, c) =>
        {
            c["sub"] = "hub";
            c["token_use"] = "hub_service";
            c["service_id"] = _h.Hub.ServiceId;
            wijzig(c);
        });
        var verkeerd = await _h.RoepHub("connector.health", Dienst(c => c["service_id"] = "99999999-9999-4999-8999-999999999999"));
        Assert.Equal((401, "unauthorized", "token_use_invalid"), (verkeerd.Status, verkeerd.Code, verkeerd.Reden));
        var zonder = await _h.RoepHub("connector.health", Dienst(c => c.Remove("service_id")));
        Assert.Equal((401, "token_use_invalid"), (zonder.Status, zonder.Reden));
        var lijst = await _h.RoepHub("connector.health", Dienst(c => c["aud"] = new JsonArray("jelly-leon")));
        Assert.Equal((401, "invalid_token"), (lijst.Status, lijst.Reden));

        // Rol kind wint van admin in hetzelfde token.
        var kind = await _h.RoepHub("connector.discover", _h.Hub.Token(_h.Klok.Nu, "admin", (_, c) => c["roles"] = new JsonArray("admin", "kind")));
        Assert.Equal((403, "forbidden", "role_kind"), (kind.Status, kind.Code, kind.Reden));
    }

    [Fact]
    public async Task HergebruikteJti_BlijftGeweigerdNaEenHerstartOpDezelfdeOpslag()
    {
        _h.Koppel();
        var token = _h.Hub.Token(_h.Klok.Nu, "admin");
        Assert.Equal(501, (await _h.RoepHub("connector.propose", token)).Status);

        // Negatief (d): de plugin stopt (alle diensten weg) en start een nieuwe instantie op dezelfde map.
        await _h.Diensten.DisposeAsync();
        using var herstart = new Harnas(map: _h.Map);
        herstart.Klok.Nu = _h.Klok.Nu;
        await herstart.Dienst<SecretStore>().StartAsync(TestContext.Current.CancellationToken);
        Assert.NotNull(herstart.Dienst<HubPin>().Huidig);

        var opnieuw = await herstart.RoepHub("connector.propose", token);
        Assert.Equal((401, "unauthorized", "token_replayed"), (opnieuw.Status, opnieuw.Code, opnieuw.Reden));
        Assert.Equal("token_replayed", (await herstart.RoepHub("connector.apply", token)).Reden);

        // Lezen binnen de levensduur mag; een nieuw token voor een mutatie gaat gewoon door.
        Assert.Equal(200, (await herstart.RoepHub("connector.discover", token)).Status);
        Assert.Equal(501, (await herstart.RoepHub("connector.propose", _h.Hub.Token(_h.Klok.Nu, "admin"))).Status);
    }
}
