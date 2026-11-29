using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations;

/// <summary>De privacykeuzes van één gebruiker (B03-034). Alleen de gebruiker zelf zet een opt-in aan.</summary>
internal sealed record ProfielKeuzes(bool DeeltMijn = false, bool GebruiktAnderen = false, bool EvaluatieUit = false, string[]? Vergrendeld = null)
{
    public const string Delen = "household_share_mine";
    public const string Gebruiken = "household_use_others";
    public const string Evaluatie = "evaluation_opt_out";
    public const string Exploratie = "exploration_level";

    /// <summary>De velden die een beheerder mag vergrendelen; vergrendeld betekent altijd uit.</summary>
    public static readonly string[] Huishoudvelden = [Delen, Gebruiken];

    public string[] Velden => Vergrendeld ?? [];

    public JsonObject Json() => new()
    {
        [Delen] = DeeltMijn,
        [Gebruiken] = GebruiktAnderen,
        [Evaluatie] = EvaluatieUit,
        ["locked_fields"] = new JsonArray(Velden.Order(StringComparer.Ordinal).Select(v => (JsonNode)v).ToArray()),
    };

    public string Etag => "\"" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Json().ToJsonString())))[..16] + "\"";

    public static ProfielKeuzes Van(string? inhoud)
    {
        if (inhoud is null)
        {
            return new();
        }

        var o = JsonNode.Parse(inhoud) as JsonObject ?? throw Fouten.OpslagOnbeschikbaar();
        return new(o[Delen]?.GetValue<bool>() == true, o[Gebruiken]?.GetValue<bool>() == true, o[Evaluatie]?.GetValue<bool>() == true,
            o["locked_fields"] is JsonArray lijst ? lijst.Select(v => v!.GetValue<string>()).ToArray() : []);
    }
}

/// <summary>Profielkeuzes en de nachtelijke momentopname van huishoudsignalen (B03-034).</summary>
internal sealed partial class RecommendationsModule
{
    private const string HuishoudStempel = "household_computed";

    /// <summary>De opgeslagen keuzes van een gebruiker (zonder de kinderregels; zie <see cref="AanbevelingsProfielen"/>).</summary>
    internal ProfielKeuzes LeesKeuzes(Guid gebruiker) => Db.Met(v => Keuzes(v, gebruiker));

    /// <summary>Wijzigt de keuzes met een optimistische vergrendeling op de ETag van de opgeslagen keuzes.</summary>
    internal ProfielKeuzes WijzigKeuzes(Guid gebruiker, string ifMatch, Func<ProfielKeuzes, ProfielKeuzes> wijzig, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        var huidig = Keuzes(v, gebruiker);
        if (huidig.Etag != ifMatch)
        {
            throw Fouten.PreconditieMislukt(huidig.Etag);
        }

        var nieuw = wijzig(huidig);
        JlDatabase.Voer(v, "INSERT INTO rec_user_settings(gebruiker, inhoud, gewijzigd) VALUES($g, $i, $nu) "
            + "ON CONFLICT(gebruiker) DO UPDATE SET inhoud=excluded.inhoud, gewijzigd=excluded.gewijzigd",
            ("$g", Id(gebruiker)), ("$i", nieuw.Json().ToJsonString()), ("$nu", nu.ToUnixTimeSeconds()));
        return nieuw;
    });

    private static ProfielKeuzes Keuzes(SqliteConnection v, Guid gebruiker) =>
        ProfielKeuzes.Van(JlDatabase.Scalar(v, "SELECT inhoud FROM rec_user_settings WHERE gebruiker=$g", ("$g", Id(gebruiker))) as string);

    /// <summary>Wanneer de momentopname voor het laatst is berekend; null als er geen is.</summary>
    internal DateTimeOffset? HuishoudenBerekend() => !Db.Bestaat ? null : Db.Met(v =>
        JlDatabase.Scalar(v, "SELECT waarde FROM rec_model_meta WHERE sleutel=$s", ("$s", HuishoudStempel)) is string w
            ? DateTimeOffset.FromUnixTimeSeconds(long.Parse(w, System.Globalization.CultureInfo.InvariantCulture)) : (DateTimeOffset?)null);

    /// <summary>Vervangt de momentopname in één transactie: per deler de bekeken items.</summary>
    internal void ZetHuishouden(IReadOnlyDictionary<Guid, IReadOnlyCollection<string>> delers, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        JlDatabase.Voer(v, "DELETE FROM rec_household");
        foreach (var (deler, items) in delers)
        {
            foreach (var item in items)
            {
                JlDatabase.Voer(v, "INSERT OR IGNORE INTO rec_household(gebruiker, item) VALUES($g, $i)", ("$g", Id(deler)), ("$i", item));
            }
        }

        return JlDatabase.Voer(v, "INSERT INTO rec_model_meta(sleutel, waarde) VALUES($s, $w) ON CONFLICT(sleutel) DO UPDATE SET waarde=excluded.waarde",
            ("$s", HuishoudStempel), ("$w", nu.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture)));
    });

    /// <summary>Huishoudsignalen uit: de momentopname verdwijnt helemaal.</summary>
    internal void WisHuishouden()
    {
        if (Db.Bestaat)
        {
            Db.Transactioneel(v => JlDatabase.Voer(v, "DELETE FROM rec_household")
                + JlDatabase.Voer(v, "DELETE FROM rec_model_meta WHERE sleutel=$s", ("$s", HuishoudStempel)));
        }
    }

    /// <summary>De momentopname: per deler (account-ID zonder streepjes) de bekeken items.</summary>
    internal IReadOnlyDictionary<string, HashSet<string>> LeesHuishouden() => !Db.Bestaat ? new Dictionary<string, HashSet<string>>() : Db.Met(v =>
        JlDatabase.Rijen(v, "SELECT gebruiker, item FROM rec_household ORDER BY gebruiker, item")
            .GroupBy(r => (string)r[0]!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(r => (string)r[1]!).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal));
}
