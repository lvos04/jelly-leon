using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Jellyfin.Plugin.JellyLeon.Core.Outbox;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Serialization;
using Moq;
using Xunit;
using JlOutbox = Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox;

namespace Jellyfin.Plugin.JellyLeon.Tests.Recommendations;

/// <summary>
/// B03-035 (F2.5.2, F2.5.4, F2.5.5): status, herberekening, providervolgorde, events en de Hub-kant. Module uit geeft op
/// elke F2-route 404 (ADR-0030, besluit Z-19); zonder aanmelding 401; de Hub ziet alleen aantallen en ondoorzichtige ID's.
/// </summary>
public sealed class RecommendationsApiTests : IDisposable
{
    private readonly ProefHuis _huis = new();

    public void Dispose() => _huis.Dispose();

    private static string[] Sleutel() => ["Idempotency-Key: " + Guid.NewGuid()];

    private List<JsonObject> Events() => _huis.H.Dienst<JlOutbox>().Lees(0, 500).Events
        .Where(e => ((string?)e["event_type"])?.StartsWith("media.recommender.", StringComparison.Ordinal) == true).Select(e => e.AsObject()).ToList();

    public RecommendationsApiTests()
    {
        // De proefbibliotheek met echte (lokale) LibraryOptions: eerst zonder Similar-volgorde.
        CollectionFolder.XmlSerializer ??= Mock.Of<IXmlSerializer>();
        _huis.Map.Path = Path.Combine(_huis.H.Map, "bibliotheek-" + _huis.Map.Id.ToString("N"));
        ZetVolgorde();
        _huis.H.Bibliotheek.Setup(b => b.GetItemById<CollectionFolder>(_huis.Map.Id)).Returns(_huis.Map);
    }

    private void ZetVolgorde(params string[] volgorde) => CollectionFolder.SaveLibraryOptions(_huis.Map.Path,
        new LibraryOptions { TypeOptions = [new TypeOptions { Type = "Movie", SimilarItemProviderOrder = volgorde }] });

    [Fact]
    public async Task Status_VolgtF2Schema_ZonderVolgordeIsDegraded_MetVolgordeHealthy()
    {
        _huis.Film("Geheime titel");
        var beheerder = _huis.Gebruiker("beheer");

        var status = await _huis.Roep(beheerder, "recommendations.status", beheerder: true);

        Assert.Equal(200, status.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecStatus", status.Json!));
        Assert.Equal(("degraded", "provider_order_not_first", 1), ((string)status.Json!["status"]!, (string?)status.Json["reason_code"], (int)status.Json["libraries_without_order"]!));
        Assert.Equal("off", (string)status.Json["embeddings"]!["mode"]!);
        Assert.Equal((403, "forbidden"), Code(await _huis.Roep(_huis.Gebruiker("gewoon"), "recommendations.status")));

        ZetVolgorde("Jelly Leon", "Default");
        status = await _huis.Roep(beheerder, "recommendations.status", beheerder: true);
        // B03-039: zonder afgeronde herberekening nooit groen.
        Assert.Equal(("unknown", (string?)null, 0), ((string)status.Json!["status"]!, (string?)status.Json["reason_code"], (int)status.Json["libraries_without_order"]!));
        Assert.True((bool)status.Json["provider_order"]![0]!["first"]!);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecStatus", status.Json!));

        _huis.Module.VraagHerberekening();
        _huis.H.Dienst<AanbevelingsOnderhoud>().Ronde(magLicht: true);
        status = await _huis.Roep(beheerder, "recommendations.status", beheerder: true);
        Assert.Equal(("healthy", (string?)null), ((string)status.Json!["status"]!, (string?)status.Json["reason_code"]));
    }

    [Fact]
    public void Herberekening_PauzeertTussenProfielenBijKijksessie_EnHervat()
    {
        _huis.Film("A");
        foreach (var naam in new[] { "een", "twee", "drie" })
        {
            _huis.Gebruiker(naam);
        }

        var onderhoud = _huis.H.Dienst<AanbevelingsOnderhoud>();
        // De planner zegt bij het tweede profiel nee (kijksessie of transcode) en daarna twee keer nog steeds nee.
        var antwoorden = new Queue<bool>([true, false, false, false, true, true]);
        var gevraagd = 0;
        onderhoud.MagNu = () => { gevraagd++; return antwoorden.Count == 0 || antwoorden.Dequeue(); };
        onderhoud.PauzeStap = TimeSpan.Zero;
        try
        {
            _huis.Module.VraagHerberekening();
            onderhoud.Ronde(magLicht: true);
            Assert.Equal(1, onderhoud.Pauzes);
            Assert.Equal(6, gevraagd);
            Assert.Equal("ok", _huis.Module.Meta("rebuild_state"));
            Assert.Equal("3", _huis.Module.Meta("users_cold"));

            // Tegenproef: de planner blijft ja zeggen, dan pauzeert niets.
            onderhoud.MagNu = () => true;
            _huis.Module.VraagHerberekening();
            onderhoud.Ronde(magLicht: true);
            Assert.Equal(0, onderhoud.Pauzes);
        }
        finally
        {
            onderhoud.MagNu = null;
            onderhoud.PauzeStap = TimeSpan.FromSeconds(2);
        }
    }

    [Fact]
    public async Task Rebuild_DoorDePlannerGeweigerd_DegradedRebuildNotAllowed_LaatsteModelBlijft()
    {
        _huis.Film("A");
        _huis.Kijk(_huis.Gebruiker("kijker"), _huis.Film("B"));
        var beheerder = _huis.Gebruiker("beheer");
        ZetVolgorde("Jelly Leon", "Default");
        var onderhoud = _huis.H.Dienst<AanbevelingsOnderhoud>();
        _huis.Module.VraagHerberekening();
        onderhoud.Ronde(magLicht: true);
        async Task<JsonObject> Status() => (await _huis.Roep(beheerder, "recommendations.status", beheerder: true)).Json!.AsObject();
        var voor = (await Status())["model"]!.ToJsonString();

        // Tegenproef: zonder wachtende herberekening zegt een planner-nee niets over het model.
        onderhoud.Ronde(magLicht: false);
        Assert.Equal("healthy", (string)(await Status())["status"]!);

        _huis.Module.VraagHerberekening();
        onderhoud.Ronde(magLicht: false);
        onderhoud.Ronde(magLicht: false);
        var status = await Status();
        Assert.Equal(("degraded", "rebuild_not_allowed"), ((string)status["status"]!, (string?)status["reason_code"]));
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecStatus", status));
        Assert.Equal(voor, status["model"]!.ToJsonString());
        Assert.Equal("queued", _huis.Module.Meta("rebuild_state"));
        var gemeld = Assert.Single(Events(), e => (string?)e["event_type"] == RecommendationsModule.DegradedEvent);
        Assert.Equal("rebuild_not_allowed", (string)gemeld["payload"]!["reason_code"]!);

        // De planner laat het daarna toe: de herberekening draait, de status herstelt en recovered noemt de reden.
        onderhoud.Ronde(magLicht: true);
        Assert.Equal(("healthy", "ok"), ((string)(await Status())["status"]!, _huis.Module.Meta("rebuild_state")));
        var hersteld = Assert.Single(Events(), e => (string?)e["event_type"] == RecommendationsModule.RecoveredEvent);
        Assert.Equal("rebuild_not_allowed", (string)hersteld["payload"]!["previous_reason_code"]!);
    }

    [Fact]
    public void Voorladen_NaDeStart_AlleenMetDePlanner_PauzeertTussenGebruikers()
    {
        _huis.Film("A");
        foreach (var naam in new[] { "een", "twee", "drie" })
        {
            _huis.Gebruiker(naam);
        }

        var onderhoud = _huis.H.Dienst<AanbevelingsOnderhoud>();
        onderhoud.PauzeStap = TimeSpan.Zero;
        try
        {
            // Geen licht werk toegestaan: niets vooraf geladen, de volgende ronde probeert het opnieuw.
            onderhoud.Ronde(magLicht: false);
            Assert.False(onderhoud.Voorgeladen);

            // Bij de tweede gebruiker zegt de planner even nee (kijksessie): pauze, daarna verder op dezelfde plek.
            var antwoorden = new Queue<bool>([true, false, true, true]);
            onderhoud.MagNu = () => antwoorden.Count == 0 || antwoorden.Dequeue();
            onderhoud.Ronde(magLicht: true);
            Assert.True(onderhoud.Voorgeladen);
            Assert.Equal(1, onderhoud.Pauzes);
            Assert.Empty(antwoorden);
            // Voorladen is geen herberekening: de status blijft zonder afgeronde herberekening.
            Assert.NotEqual("ok", _huis.Module.Meta("rebuild_state"));
        }
        finally
        {
            onderhoud.MagNu = null;
            onderhoud.PauzeStap = TimeSpan.FromSeconds(2);
        }
    }

    [Fact]
    public async Task Rebuild_ViaDePlanner_HooguitEenTegelijk_MeldtRebuilt()
    {
        _huis.Film("A");
        _huis.Film("B");
        var kijker = _huis.Gebruiker("kijker");
        _huis.Kijk(kijker, _huis.Film("C"));
        var beheerder = _huis.Gebruiker("beheer");
        Assert.Equal((403, "forbidden"), Code(await _huis.Roep(kijker, "recommendations.rebuild", kop: Sleutel())));

        var taak = await _huis.Roep(beheerder, "recommendations.rebuild", kop: Sleutel(), beheerder: true);
        Assert.Equal(202, taak.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecTaak", taak.Json!));
        var dubbel = await _huis.Roep(beheerder, "recommendations.rebuild", kop: Sleutel(), beheerder: true);
        Assert.Equal((409, "conflict", "rebuild_running"), (dubbel.Status, dubbel.Code, dubbel.Reden));

        // De planner laat nu geen licht werk toe: de taak blijft wachten.
        _huis.H.Dienst<AanbevelingsOnderhoud>().Ronde(magLicht: false);
        Assert.Equal("queued", _huis.Module.Meta("rebuild_state"));
        _huis.H.Dienst<AanbevelingsOnderhoud>().Ronde(magLicht: true);

        var model = (await _huis.Roep(beheerder, "recommendations.status", beheerder: true)).Json!["model"]!;
        Assert.Equal((3, 1, 1), ((int)model["items"]!, (int)model["users_warm"]!, (int)model["users_cold"]!));
        Assert.NotNull((string?)model["trained_at"]);
        var rebuilt = Assert.Single(Events(), e => (string?)e["event_type"] == RecommendationsModule.RebuiltEvent);
        Assert.Equal(3, (int)rebuilt["payload"]!["items"]!);
        Assert.Equal(202, (await _huis.Roep(beheerder, "recommendations.rebuild", kop: Sleutel(), beheerder: true)).Status);
    }

    [Fact]
    public void Events_DrieSegmenten_SchemaWeigertTitelEnGebruikersId()
    {
        var film = _huis.Film("Geheime titel");
        var kijker = _huis.Gebruiker("kijker");
        _huis.Kijk(kijker, film);

        _huis.H.Dienst<AanbevelingsOnderhoud>().Ronde(magLicht: true);
        ZetVolgorde("Jelly Leon");
        _huis.H.Klok.Nu = _huis.H.Klok.Nu.AddMinutes(5);
        _huis.H.Dienst<AanbevelingsOnderhoud>().Ronde(magLicht: true);
        _huis.H.Dienst<AanbevelingsOnderhoud>().Ronde(magLicht: true);
        _huis.Module.MaakExport(_huis.H.Klok.Nu);

        var events = Events();
        Assert.Equal(["media.recommender.degraded", "media.recommender.recovered", "media.recommender.exported"],
            events.Select(e => (string)e["event_type"]!).ToArray());
        Assert.Equal(300, (int)events[1]["payload"]!["duration_s"]!);
        foreach (var e in events)
        {
            Assert.Equal(3, ((string)e["event_type"]!).Split('.').Length);
            Assert.Null(RecommendationsModule.EventAfwijking((string)e["event_type"]!, e["payload"]!.AsObject()));
            Assert.Null(InhoudsBewaker.EersteOvertreding(e["payload"]));
            Assert.Equal("jelly-leon", (string)e["entity"]!["id"]!);
            foreach (var verboden in new[] { "Geheime titel", kijker.Id.ToString("N"), kijker.Id.ToString("D"), "kijker", film.Id.ToString("N"), _huis.Map.Id.ToString("N") })
            {
                Assert.DoesNotContain(verboden, e.ToJsonString(), StringComparison.OrdinalIgnoreCase);
            }
        }

        var nu = JlOutbox.Iso(_huis.H.Klok.Nu);
        Assert.Equal("title", RecommendationsModule.EventAfwijking(RecommendationsModule.DegradedEvent,
            new JsonObject { ["reason_code"] = "orphan_surge", ["since"] = nu, ["title"] = "geheime-titel" }));
        Assert.Equal("user_id", RecommendationsModule.EventAfwijking(RecommendationsModule.RebuiltEvent,
            new JsonObject { ["model_version"] = "klassiek-1", ["items"] = 1, ["duration_ms"] = 1, ["embeddings_mode"] = "off", ["schema_version"] = 3, ["user_id"] = kijker.Id.ToString("N") }));
        Assert.Equal("reason_code", RecommendationsModule.EventAfwijking(RecommendationsModule.DegradedEvent, new JsonObject { ["reason_code"] = "Geheime titel", ["since"] = nu }));
        Assert.Throws<ArgumentException>(() => _huis.Module.Meld(RecommendationsModule.DegradedEvent,
            new JsonObject { ["reason_code"] = "orphan_surge", ["since"] = nu, ["title"] = "geheime-titel" }));
        Assert.Equal(3, Events().Count);
    }

    [Fact]
    public async Task Hub_ZonderPin401NotLinked_Kind403_AlleenAggregaten()
    {
        var film = _huis.Film("Geheime titel");
        var kijker = _huis.Gebruiker("kijker");
        _huis.Kijk(kijker, film);
        _huis.Module.VraagHerberekening();
        _huis.H.Dienst<AanbevelingsOnderhoud>().Ronde(magLicht: true);

        var zonderPin = await _huis.H.RoepHub("connector.items", _huis.H.Hub.Token(_huis.H.Klok.Nu), query: "type=recommender_status");
        Assert.Equal((401, "unauthorized", "not_linked"), (zonderPin.Status, zonderPin.Code, zonderPin.Reden));

        _huis.H.Koppel();
        var kind = await _huis.H.RoepHub("connector.items", _huis.H.Hub.Token(_huis.H.Klok.Nu, "kind"), query: "type=recommender_status");
        Assert.Equal((403, "forbidden"), Code(kind));

        // Een Hub-token is geen Jellyfin-sessie: geen enkele gebruikersroute van F2, ook niet met een userId in de query (IDOR).
        _huis.H.Sessies.Wie = null;
        foreach (var route in new[] { "recommendations.home", "recommendations.feedback.list", "recommendations.settings.me.get", "recommendations.status" })
        {
            var antwoord = await _huis.H.RoepHub(route, _huis.H.Hub.Token(_huis.H.Klok.Nu, "admin"), query: "userId=" + kijker.Id);
            Assert.Equal((401, "unauthorized"), Code(antwoord));
        }

        Assert.Null(InhoudsBewaker.EersteOvertreding(_huis.Module.Statusobject(_huis.H.Klok.Nu, voorHub: true)));
        var items = await _huis.H.RoepHub("connector.items", _huis.H.Hub.Token(_huis.H.Klok.Nu), query: "type=recommender_status");
        Assert.True(items.Status == 200, items.Json?.ToJsonString());
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "ItemsPagina", items.Json!));
        var status = items.Json!["items"]![0]!;
        Assert.Equal("lt_3", (string)status["model"]!["users_warm"]!);
        Assert.StartsWith("o_", (string)status["provider_order"]![0]!["library_id"]!, StringComparison.Ordinal);
        foreach (var verboden in new[] { "Geheime titel", kijker.Id.ToString("N"), kijker.Id.ToString("D"), "kijker", film.Id.ToString("N"), _huis.Map.Id.ToString("N"), _huis.Map.Id.ToString("D") })
        {
            Assert.DoesNotContain(verboden, items.Json.ToJsonString(), StringComparison.OrdinalIgnoreCase);
        }

        var evaluaties = await _huis.H.RoepHub("connector.items", _huis.H.Hub.Token(_huis.H.Klok.Nu), query: "type=recommender_evaluation");
        Assert.Equal(200, evaluaties.Status);
        Assert.Empty(evaluaties.Json!["items"]!.AsArray());
    }

    [Fact]
    public async Task ModuleUit_ElkeF2Route404_ZonderAanmelding401_NooitEen501()
    {
        var beheerder = _huis.Gebruiker("beheer");
        _huis.H.Schakelaars.Zet(RecommendationsModule.ModuleSlug, false);
        var routes = RouteTable.Alle.Where(r => r.Module == RecommendationsModule.ModuleSlug).ToArray();
        Assert.True(routes.Length >= 15, "verwacht alle F2-routes");
        foreach (var route in routes)
        {
            var kop = new[] { "Idempotency-Key: " + Guid.NewGuid(), "If-Match: \"x\"" };
            var pad = new Dictionary<string, string> { ["id"] = Guid.NewGuid().ToString() };
            var aan = await _huis.Roep(beheerder, route.Id, route.HeeftBody ? "{}" : null, kop, pad, beheerder: true);
            Assert.True((aan.Status, aan.Code) == (404, "not_found"), route.Id + " gaf " + aan.Status + " " + aan.Code);

            _huis.H.Sessies.Wie = null;
            var anoniem = await _huis.H.Roep(route.Id, route.HeeftBody ? "{}" : null, kop, pad);
            Assert.True((anoniem.Status, anoniem.Code) == (401, "unauthorized"), route.Id + " anoniem gaf " + anoniem.Status);
        }
    }

    [Fact]
    public async Task ElkeF2Route_Geeft413BovenEenMiB_EnSleutelfouten()
    {
        var beheerder = _huis.Gebruiker("beheer");
        var groot = new byte[Fouten.MaxBodyBytes + 1];
        Array.Fill(groot, (byte)' ');
        foreach (var route in RouteTable.Alle.Where(r => r.Pad.StartsWith("/media/v1/recommendations/", StringComparison.Ordinal)))
        {
            _huis.H.Sessies.Wie = new SessieIdentiteit(beheerder.Id, true, false);
            var antwoord = await _huis.H.Roep(route.Id, kop: ["Idempotency-Key: " + Guid.NewGuid(), "If-Match: \"x\""], pad: new() { ["id"] = Guid.NewGuid().ToString() }, ruw: groot);
            Assert.True((antwoord.Status, antwoord.Code) == (413, "payload_too_large"), route.Id + " gaf " + antwoord.Status);
        }

        var film = _huis.Film("A");
        var body = "{\"item_id\":\"" + film.Id + "\",\"kind\":\"not_interested\"}";
        Assert.Equal((400, "idempotency_key_invalid"), Code(await _huis.Roep(beheerder, "recommendations.feedback.post", body, ["Idempotency-Key: geen-uuid"])));
        var mijn = await _huis.Roep(beheerder, "recommendations.settings.me.get");
        Assert.Equal((428, "precondition_required"), Code(await _huis.Roep(beheerder, "recommendations.settings.me.put", "{}", Sleutel())));
        Assert.Equal((412, "precondition_failed"), Code(await _huis.Roep(beheerder, "recommendations.settings.me.put", "{}", [.. Sleutel(), "If-Match: \"oud\""])));
        Assert.Equal(200, (await _huis.Roep(beheerder, "recommendations.settings.me.put", "{}", [.. Sleutel(), "If-Match: " + mijn.Kop["ETag"]])).Status);
    }

    [Fact]
    public async Task ProviderVolgorde_TerugzettenIsByteGelijk_UninstallPrepareGeeftAantalEnExport()
    {
        var beheerder = _huis.Gebruiker("beheer");
        var onbekend = await _huis.Roep(beheerder, "recommendations.provider_order.restore", "{\"library_id\":\"" + Guid.NewGuid() + "\"}", Sleutel(), beheerder: true);
        Assert.Equal((404, "not_found"), Code(onbekend));
        Assert.Equal((422, "validation_error"), Code(await _huis.Roep(beheerder, "recommendations.provider_order.restore", "{\"library_id\":\"x\"}", Sleutel(), beheerder: true)));

        var klaar = await _huis.Roep(beheerder, "recommendations.prepare_removal", kop: Sleutel(), beheerder: true);
        Assert.Equal(200, klaar.Status);
        Assert.Empty(SchemaControle.Afwijkingen(OpenApiBouwer.Bouw(), "RecVerwijderVoorbereid", klaar.Json!));
        Assert.Equal(0, (int)klaar.Json!["restored_libraries"]!);
        Assert.StartsWith("recommendations-export-", (string)klaar.Json["export_id"]!, StringComparison.Ordinal);
    }

    private static (int, string?) Code(Antwoord a) => (a.Status, a.Code);
}
