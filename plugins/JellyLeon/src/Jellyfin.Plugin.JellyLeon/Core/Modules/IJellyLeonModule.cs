using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Jellyfin.Plugin.JellyLeon.Core.Modules;

/// <summary>Eén regel van het register van persoonsgegevens (plan §10.9).</summary>
internal sealed record PersoonsgegevenRegel(string Module, string Tabel, string Gegeven, string Doel, string Bewaartermijn, string BijVerwijderen);

/// <summary>
/// Een module van de ene plugin (ADR-0016): eigen schakelaar, eigen SQLite-bestand, eigen routes, itemtypes, events
/// en jobtypes. Staat de module uit, dan bestaan die delen voor de buitenwereld niet.
/// </summary>
internal interface IJellyLeonModule
{
    /// <summary>Gets de vaste korte naam (kleine letters), ook de mapnaam onder <c>jelly-leon/</c>.</summary>
    string Slug { get; }

    string Naam { get; }

    IReadOnlyList<string> ItemTypes { get; }

    IReadOnlyList<string> EventTypes { get; }

    IReadOnlyList<string> JobTypes { get; }

    IReadOnlyList<PersoonsgegevenRegel> Persoonsgegevens { get; }

    /// <summary>Connector-items van één type: alleen aantallen en ondoorzichtige ID's, elk met <c>observed_at</c>.</summary>
    IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu);

    /// <summary>Het bewijs bij een ondoorzichtig ID voor <c>GET /connector/v1/evidence/{id}</c>; <c>null</c> als de module dat niet kent (404).</summary>
    JsonObject? ConnectorBewijs(string id, DateTimeOffset nu) => null;

    /// <summary>Verwijdert alles van één gebruiker uit de eigen opslag; geeft het aantal verwijderde rijen.</summary>
    int VerwijderGebruiker(Guid gebruiker);

    /// <summary>Telt de rijen die nog naar de gebruiker verwijzen (bewijs voor de UserDeleted-test).</summary>
    int TelGebruiker(Guid gebruiker);

    /// <summary>Haalt na een verwijdering ook de resten uit het logbestand van de eigen database (WAL).</summary>
    void WisSporen();

    /// <summary>Opent de eigen opslag; gooit bij een fout (voor de health-check).</summary>
    void ControleerOpslag();

    /// <summary>Export van de eigen gegevens zonder persoonsgegevens en zonder geheimen.</summary>
    JsonObject Exporteer();

    JsonObject ImporteerVoorbeeld(JsonObject bundel, string aanvrager, DateTimeOffset nu);

    JsonObject Importeer(string previewHash, string aanvrager, DateTimeOffset nu);
}
