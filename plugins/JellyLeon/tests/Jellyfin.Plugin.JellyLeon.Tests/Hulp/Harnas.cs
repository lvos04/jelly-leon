using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Connector;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Hub;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaSegments;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Persistence;
using MediaBrowser.Controller.Session;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace Jellyfin.Plugin.JellyLeon.Tests.Hulp;

internal sealed class NepKlok : TimeProvider
{
    public DateTimeOffset Nu { get; set; } = new(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Nu;
}

internal sealed class NepSchakelaars : IModuleSwitches
{
    private readonly Dictionary<string, bool> _stand = new(StringComparer.Ordinal);

    public string Etag => "\"" + string.Join(';', _stand.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => s.Key + "=" + s.Value)) + "\"";

    public HashSet<Guid> Gasten { get; } = [];

    public bool HeeftGasten => Gasten.Count > 0;

    public int GroepBewaarUren { get; set; } = 6;

    public (int PerDag, int BewaarDagen) Meldingen { get; set; } = (20, 30);

    public (string Doorgeven, bool Leren) SegmentLeren { get; set; } = ("propose", true);

    public bool SyncSeedAan { get; set; } = true;

    public (string Beleid, int Wachttijd) Haperbeleid { get; set; } = ("wachten", 10);

    public (string Admission, int MaxParticipants, int LaneHoldMinuten) Toelating { get; set; } = ("waarschuwen", 8, 30);

    public Jellyfin.Plugin.JellyLeon.Configuration.PlannerOptions? Planner { get; set; }

    public string? MediaGuardDeeplink { get; set; }

    public Jellyfin.Plugin.JellyLeon.Configuration.TranslationOptions? Vertaling { get; set; }

    public void ZetVertaling(Jellyfin.Plugin.JellyLeon.Configuration.TranslationOptions nieuw) => Vertaling = nieuw;

    public WatchInstellingen LeesWatch() => new(Toelating.Admission, Toelating.MaxParticipants, Toelating.LaneHoldMinuten, GroepBewaarUren, SyncSeedAan,
        Haperbeleid.Beleid, Haperbeleid.Wachttijd, [.. Gasten], [.. VerzorgersVan.Select(k => (k.Key, (Guid[])[.. k.Value]))]);

    public void ZetWatch(WatchInstellingen nieuw)
    {
        (Toelating, GroepBewaarUren, SyncSeedAan, Haperbeleid) = ((nieuw.Admission, nieuw.MaxParticipants, nieuw.LaneHoldMinutes), nieuw.RetentionHours,
            nieuw.SyncSeed, (nieuw.LaggardPolicy, nieuw.LaggardGraceSeconds));
        Gasten.Clear();
        Gasten.UnionWith(nieuw.Guests);
        VerzorgersVan.Clear();
        foreach (var (kind, verzorgers) in nieuw.Kids)
        {
            VerzorgersVan[kind] = [.. verzorgers];
        }
    }

    public void VerwijderGast(Guid gebruiker) => Gasten.Remove(gebruiker);

    public bool IsGast(Guid gebruiker) => Gasten.Contains(gebruiker);

    /// <summary>Gets de verzorgers per kind (WatchTogether.KidGuardians).</summary>
    public Dictionary<Guid, List<Guid>> VerzorgersVan { get; } = [];

    public IReadOnlyList<Guid> Verzorgers(Guid kind) => VerzorgersVan.GetValueOrDefault(kind) ?? [];

    public void VerwijderVerzorger(Guid gebruiker)
    {
        VerzorgersVan.Remove(gebruiker);
        foreach (var lijst in VerzorgersVan.Values)
        {
            lijst.Remove(gebruiker);
        }
    }

    public void VerwijderSegmentEditor(Guid gebruiker) => Editors.Remove(gebruiker);

    public bool IsAan(string slug) => _stand.GetValueOrDefault(slug);

    public HashSet<Guid> Editors { get; } = [];

    public bool IsSegmentEditor(Guid gebruiker) => Editors.Contains(gebruiker);

    public void Zet(string slug, bool aan) => _stand[slug] = aan;
}

internal sealed class NepSessies : ISessionAuthenticator
{
    /// <summary>Gets or sets de identiteit; <c>null</c> betekent: niet aangemeld.</summary>
    public SessieIdentiteit? Wie { get; set; } = new(Guid.Parse("11111111-2222-4333-8444-555555555555"), true, false);

    public Task<SessieIdentiteit> AuthenticeerAsync(HttpRequest verzoek) =>
        Wie is null ? throw Fouten.NietGeauthenticeerd("invalid_token") : Task.FromResult(Wie);
}

internal sealed class NepMedia : IMediaMappen
{
    public List<string> Mappen { get; } = [];

    public IReadOnlyList<string> Paden() => Mappen;

    public List<string> Schrijvend { get; } = [];

    public IReadOnlyList<string> SchrijvendeOpties() => Schrijvend;
}

/// <summary>Een nagebouwde Hub die tokens tekent met een tweede, onafhankelijke Ed25519-implementatie.</summary>
internal sealed class NepHub
{
    private readonly Ed25519PrivateKeyParameters _jwt;
    private readonly Ed25519PrivateKeyParameters _policy;

    public NepHub()
    {
        _jwt = Nieuw();
        _policy = Nieuw();
    }

    public string ServiceId { get; } = "0b9f6a52-7c1d-4e8a-9b3f-2d5e6f708192";

    public string Kid => KidVan(_jwt);

    public static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public JsonObject Keyset() => new()
    {
        ["jwks"] = new JsonObject { ["keys"] = new JsonArray(Jwk(_jwt)) },
        ["policy_public_key"] = Jwk(_policy),
    };

    public HubKeySet Sleutels() => HubKeySet.Parse(Keyset(), "keyset");

    /// <summary>Een geldig gebruikers-JWT; <paramref name="wijzig"/> mag claims en header aanpassen.</summary>
    public string Token(DateTimeOffset nu, string rol = "viewer", Action<JsonObject, JsonObject>? wijzig = null, bool metPolicysleutel = false)
    {
        var sleutel = metPolicysleutel ? _policy : _jwt;
        var header = new JsonObject { ["alg"] = "EdDSA", ["typ"] = "JWT", ["kid"] = KidVan(sleutel) };
        var t = nu.ToUnixTimeSeconds();
        var claims = new JsonObject
        {
            ["iss"] = "hub",
            ["aud"] = "jelly-leon",
            ["sub"] = "7d0c1a52-3f64-4b7e-8a11-9c2f5e6d7a80",
            ["token_use"] = "user",
            ["roles"] = new JsonArray(rol),
            ["iat"] = t,
            ["nbf"] = t,
            ["exp"] = t + 60,
            ["jti"] = Guid.NewGuid().ToString(),
        };
        wijzig?.Invoke(header, claims);
        return Teken(header, claims, sleutel);
    }

    public string DienstToken(DateTimeOffset nu) => Token(nu, "service", (_, c) =>
    {
        c["sub"] = "hub";
        c["token_use"] = "hub_service";
        c["service_id"] = ServiceId;
    });

    public string Teken(JsonObject header, JsonObject claims, Ed25519PrivateKeyParameters? sleutel = null)
    {
        var invoer = B64(Encoding.UTF8.GetBytes(header.ToJsonString())) + "." + B64(Encoding.UTF8.GetBytes(claims.ToJsonString()));
        var signer = new Ed25519Signer();
        signer.Init(true, sleutel ?? _jwt);
        var bytes = Encoding.ASCII.GetBytes(invoer);
        signer.BlockUpdate(bytes, 0, bytes.Length);
        return invoer + "." + B64(signer.GenerateSignature());
    }

    public static Ed25519PrivateKeyParameters Nieuw()
    {
        var generator = new Ed25519KeyPairGenerator();
        generator.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        return (Ed25519PrivateKeyParameters)generator.GenerateKeyPair().Private;
    }

    private static string KidVan(Ed25519PrivateKeyParameters sleutel) =>
        Convert.ToHexStringLower(SHA256.HashData(sleutel.GeneratePublicKey().GetEncoded()))[..16];

    private static JsonObject Jwk(Ed25519PrivateKeyParameters sleutel) => new()
    {
        ["kty"] = "OKP",
        ["crv"] = "Ed25519",
        ["x"] = B64(sleutel.GeneratePublicKey().GetEncoded()),
        ["kid"] = KidVan(sleutel),
        ["use"] = "sig",
        ["alg"] = "EdDSA",
    };
}

internal sealed record Antwoord(int Status, JsonNode? Json, IReadOnlyDictionary<string, string> Kop)
{
    public string? Code => Json?["code"]?.GetValue<string>();

    public string? Reden => Json?["details"]?["reason"]?.GetValue<string>();
}

/// <summary>
/// Bouwt de plugin op met de echte registratie (PluginServiceRegistrator) in een tijdelijke map en roept routes aan via
/// het echte filter, de echte pipeline en de echte controller — zonder webserver.
/// </summary>
internal sealed class Harnas : IDisposable
{
    private static readonly Dictionary<string, MethodInfo> _acties = typeof(Plugin).Assembly.GetTypes()
        .Where(t => typeof(ControllerBase).IsAssignableFrom(t))
        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        .Where(m => m.GetCustomAttribute<JlRouteAttribute>() is not null)
        .ToDictionary(m => m.GetCustomAttribute<JlRouteAttribute>()!.Id, StringComparer.Ordinal);

    private readonly bool _eigenMap;

    /// <param name="gebruikServerauth">De echte serveraanmelding in plaats van <see cref="NepSessies"/>.</param>
    /// <param name="extraDiensten">Extra registraties.</param>
    /// <param name="map">Een bestaande map van een ander harnas: een "herstart" op dezelfde opslag (die map ruimt het andere harnas op).</param>
    public Harnas(bool gebruikServerauth = false, Action<IServiceCollection>? extraDiensten = null, string? map = null)
    {
        _eigenMap = map is null;
        Map = map ?? Directory.CreateTempSubdirectory("jl-test-").FullName;
        var paden = new Mock<IApplicationPaths>();
        paden.SetupGet(p => p.DataPath).Returns(Path.Combine(Map, "data"));
        paden.SetupGet(p => p.CachePath).Returns(Path.Combine(Map, "cache"));
        var diensten = new ServiceCollection();
        diensten.AddLogging();
        diensten.AddSingleton<TimeProvider>(Klok);
        diensten.AddSingleton(paden.Object);
        diensten.AddSingleton(Mock.Of<ISessionManager>());
        diensten.AddSingleton(Mock.Of<MediaBrowser.Controller.MediaEncoding.ITranscodeManager>());
        diensten.AddSingleton(Mock.Of<MediaBrowser.Controller.MediaEncoding.IMediaEncoder>());
        diensten.AddSingleton(Bibliotheek.Object);
        diensten.AddSingleton(Bronnen.Object);
        diensten.AddSingleton(Mock.Of<IMediaSegmentManager>());
        diensten.AddSingleton(Hoofdstukken.Object);
        diensten.AddSingleton(Authenticatie.Object);
        diensten.AddSingleton(Gebruikers.Object);
        new PluginServiceRegistrator().RegisterServices(diensten, Mock.Of<IServerApplicationHost>());

        diensten.AddSingleton<IModuleSwitches>(Schakelaars);
        if (!gebruikServerauth)
        {
            diensten.AddSingleton<ISessionAuthenticator>(Sessies);
        }
        diensten.AddSingleton<IMediaMappen>(Media);
        extraDiensten?.Invoke(diensten);
        Diensten = diensten.BuildServiceProvider();
    }

    public string Map { get; }

    public NepKlok Klok { get; } = new();

    public NepSchakelaars Schakelaars { get; } = new();

    public NepSessies Sessies { get; } = new();

    public Mock<ILibraryManager> Bibliotheek { get; } = new();
    public Mock<IChapterRepository> Hoofdstukken { get; } = new();

    public Mock<IMediaSourceManager> Bronnen { get; } = new();

    public Mock<IAuthService> Authenticatie { get; } = new();

    public Mock<IUserManager> Gebruikers { get; } = new(MockBehavior.Strict);

    public NepMedia Media { get; } = new();

    public NepHub Hub { get; } = new();

    public ServiceProvider Diensten { get; }

    public T Dienst<T>()
        where T : notnull => Diensten.GetRequiredService<T>();

    public void Koppel()
    {
        // Het routeharnas heeft geen host die de opstartdiensten uitvoert.
        Dienst<Jellyfin.Plugin.JellyLeon.Core.Secrets.SecretStore>().StartAsync(default).GetAwaiter().GetResult();
        Dienst<HubPin>().Zet(Hub.Sleutels(), Hub.ServiceId, Klok.Nu);
    }

    /// <summary>Roept een route uit de routetabel aan. Kopregels als "Naam: waarde".</summary>
    public async Task<Antwoord> Roep(string routeId, string? body = null, string[]? kop = null, Dictionary<string, string>? pad = null, string? query = null, byte[]? ruw = null, bool chunked = false, string? verzoekPad = null)
    {
        var spec = RouteTable.Zoek(routeId);
        var actie = _acties[routeId];
        var http = new DefaultHttpContext { RequestServices = Diensten };
        var volledigPad = spec.Pad;
        foreach (var (naam, waarde) in pad ?? [])
        {
            volledigPad = volledigPad.Replace("{" + naam + "}", waarde, StringComparison.Ordinal);
        }

        http.Request.Method = spec.Methode;
        http.Request.Path = verzoekPad ?? volledigPad;
        http.Request.QueryString = new QueryString(query is null ? string.Empty : "?" + query);
        var bytes = ruw ?? (body is null ? null : Encoding.UTF8.GetBytes(body));
        if (bytes is not null)
        {
            http.Request.Body = new MemoryStream(bytes);
            if (chunked)
            {
                http.Request.Headers.TransferEncoding = "chunked";
            }
            else
            {
                http.Request.ContentLength = bytes.Length;
            }

            http.Request.ContentType = "application/json";
        }

        foreach (var regel in kop ?? [])
        {
            var deel = regel.Split(": ", 2);
            http.Request.Headers[deel[0]] = deel[1];
        }

        var controller = (ControllerBase)ActivatorUtilities.CreateInstance(Diensten, actie.DeclaringType!);
        var actieContext = new ActionContext(http, new RouteData(), new Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor());
        controller.ControllerContext = new ControllerContext(actieContext);
        var argumenten = actie.GetParameters().Select(p => (object?)(pad ?? [])[p.Name!]).ToArray();
        var voor = new ActionExecutingContext(actieContext, [], new Dictionary<string, object?>(), controller);
        ActionExecutedContext? na = null;
        await actie.GetCustomAttribute<JlRouteAttribute>()!.OnActionExecutionAsync(voor, async () =>
        {
            na = new ActionExecutedContext(actieContext, [], controller);
            try
            {
                var uitkomst = actie.Invoke(controller, argumenten);
                na.Result = uitkomst is Task<IActionResult> taak ? await taak : (IActionResult)uitkomst!;
            }
            catch (TargetInvocationException fout)
            {
                na.Exception = fout.InnerException;
            }
            catch (JlException fout)
            {
                na.Exception = fout;
            }

            return na;
        });
        var resultaat = (JlResult)(voor.Result ?? na!.Result)!;
        using var inhoud = new MemoryStream();
        http.Response.Body = inhoud;
        await resultaat.ExecuteResultAsync(actieContext);
        inhoud.Position = 0;
        var antwoord = inhoud.Length == 0 ? null : await JsonNode.ParseAsync(inhoud, cancellationToken: http.RequestAborted);
        return new Antwoord(resultaat.Status, antwoord, resultaat.Headers);
    }

    public Task<Antwoord> RoepHub(string routeId, string token, string? body = null, string[]? kop = null, string? query = null, Dictionary<string, string>? pad = null) =>
        Roep(routeId, body, [.. kop ?? [], "Authorization: Bearer " + token], pad, query);

    /// <summary>Een willekeurige waarde voor elke padparameter van een route, voor een proef die alle routes doorloopt.</summary>
    public static Dictionary<string, string> PadVoor(RouteSpec route) =>
        System.Text.RegularExpressions.Regex.Matches(route.Pad, @"\{(\w+)\}").ToDictionary(m => m.Groups[1].Value, _ => "o_" + new string('a', 32));

    public void Dispose()
    {
        Diensten.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (_eigenMap)
        {
            // Een achtergrondtaak kan nog een bestand (WAL, tijdelijk) aanmaken terwijl de map leeggaat: kort herhalen.
            for (var poging = 1; ; poging++)
            {
                try
                {
                    Directory.Delete(Map, true);
                    break;
                }
                catch (IOException) when (poging < 5)
                {
                    System.Threading.Thread.Sleep(50 * poging);
                }
            }
        }
    }
}
