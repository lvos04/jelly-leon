using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using Microsoft.Data.Sqlite;

namespace Jellyfin.Plugin.JellyLeon.Modules.Metadata;

/// <summary>
/// Module Metadata (B03-006, serverdeel, ADR-0044): externe ID's en de afleveringskoppeling per item met versie,
/// zekerheid en bron, plus correcties van de beheerder en een conflictlijst. Alles staat in metadata.db. De module
/// schrijft niets in Jellyfin (geen metadata, geen jellyfin.db, geen kijkgegevens) en niets naar MediaGuard: een
/// correctie geldt binnen deze module en overleeft daardoor elke metadataverversing van de server.
/// </summary>
internal sealed class MetadataModule : ModuleBasis
{
    public const string ModuleSlug = "metadata";
    public const string Afleveringveld = "episode";
    public const string ProviderPrefix = "provider:";

    /// <summary>Zekerheid van een waarneming die gelijk bleef, van een gewijzigde waarneming en van een correctie.</summary>
    public const double ZekerStabiel = 0.8;
    public const double ZekerGewijzigd = 0.5;
    public const double ZekerCorrectie = 1.0;

    private const string Schema = """
        CREATE TABLE externe_ids(item TEXT NOT NULL, provider TEXT NOT NULL, versie INTEGER NOT NULL, waarde TEXT NOT NULL,
            zekerheid REAL NOT NULL, gezien INTEGER NOT NULL, PRIMARY KEY(item, provider, versie));
        CREATE TABLE afleveringen(item TEXT NOT NULL, versie INTEGER NOT NULL, serie TEXT NOT NULL, waarde TEXT NOT NULL,
            volgorde TEXT NOT NULL, zekerheid REAL NOT NULL, gezien INTEGER NOT NULL, PRIMARY KEY(item, versie));
        CREATE INDEX afleveringen_serie ON afleveringen(serie);
        CREATE TABLE correcties(item TEXT NOT NULL, veld TEXT NOT NULL, waarde TEXT NOT NULL, serie TEXT,
            gebruiker TEXT NOT NULL, reden TEXT NOT NULL, gemaakt INTEGER NOT NULL, PRIMARY KEY(item, veld));
        CREATE TABLE conflicten(id INTEGER PRIMARY KEY AUTOINCREMENT, item TEXT NOT NULL, veld TEXT NOT NULL,
            waargenomen TEXT NOT NULL, vorige TEXT NOT NULL, status TEXT NOT NULL, gemaakt INTEGER NOT NULL,
            afgehandeld INTEGER, gebruiker TEXT, besluit TEXT);
        CREATE UNIQUE INDEX conflicten_open ON conflicten(item, veld) WHERE status = 'open';
        """;

    public MetadataModule(JlPaths paden, SecretStore geheimen)
        : base(paden, ModuleSlug, 365, [Schema], geheimen,
            [
                new("externe_ids", "item", "provider", "versie", "waarde", "zekerheid", "gezien"),
                new("afleveringen", "item", "versie", "serie", "waarde", "volgorde", "zekerheid", "gezien"),
                new("correcties", "item", "veld", "waarde", "serie", "gebruiker", "reden", "gemaakt"),
                new("conflicten", "id", "item", "veld", "waargenomen", "vorige", "status", "gemaakt", "afgehandeld", "gebruiker", "besluit"),
            ])
    {
    }

    public override string Naam => "Metadata";

    public override IReadOnlyList<string> ItemTypes => [];

    public override IReadOnlyList<string> EventTypes => [];

    public override IReadOnlyList<string> JobTypes => [];

    public override IReadOnlyList<PersoonsgegevenRegel> Persoonsgegevens { get; } =
    [
        new(ModuleSlug, "correcties", "account-ID van de beheerder die corrigeerde", "audit: wie een correctie maakte",
            "zolang de correctie bestaat", "account-ID wordt 'verwijderd'; de correctie zelf blijft"),
        new(ModuleSlug, "conflicten", "account-ID van de beheerder die een conflict afhandelde", "audit: wie een conflict afhandelde",
            "zolang de module-gegevens bestaan", "account-ID wordt 'verwijderd'; het besluit blijft"),
    ];

    public override IReadOnlyList<JsonObject> Items(string type, DateTimeOffset nu) => [];

    public override int VerwijderGebruiker(Guid gebruiker) =>
        Db.VerwijderModuleGebruiker(Gegevensbeheer, gebruiker, "correcties", "UPDATE correcties SET gebruiker='verwijderd' WHERE gebruiker=$g")
        + Db.VerwijderModuleGebruiker(Gegevensbeheer, gebruiker, "conflicten", "UPDATE conflicten SET gebruiker='verwijderd' WHERE gebruiker=$g");

    public override int TelGebruiker(Guid gebruiker) => (int)Db.Met(v => JlDatabase.Getal(v,
        "SELECT (SELECT COUNT(*) FROM correcties WHERE gebruiker = $g) + (SELECT COUNT(*) FROM conflicten WHERE gebruiker = $g)",
        ("$g", gebruiker.ToString("N"))));

    public override JsonObject Status(DateTimeOffset nu) => Db.Met(v => new JsonObject
    {
        ["module"] = ModuleSlug,
        ["observed_at"] = Core.Outbox.Outbox.Iso(nu),
        ["items"] = JlDatabase.Getal(v, "SELECT COUNT(*) FROM (SELECT item FROM externe_ids UNION SELECT item FROM afleveringen)"),
        ["corrections"] = JlDatabase.Getal(v, "SELECT COUNT(*) FROM correcties"),
        ["open_conflicts"] = JlDatabase.Getal(v, "SELECT COUNT(*) FROM conflicten WHERE status = 'open'"),
    });

    /// <summary>De canonieke waarde van een afleveringskoppeling (vaste sleutelvolgorde, null blijft null).</summary>
    public static string Aflevering(int? seizoen, int? aflevering, int? absoluut) =>
        new JsonObject { ["season"] = seizoen, ["episode"] = aflevering, ["absolute"] = absoluut }.ToJsonString();

    /// <summary>
    /// Legt een waarneming van de server vast. Een nieuwe of gewijzigde waarde krijgt een nieuwe versie; gewijzigd = lagere
    /// zekerheid en een open conflict ter beoordeling. Een correctie blijft staan: een afwijkende waarneming wordt alleen
    /// een conflict. Er wordt nooit iets teruggeschreven naar de server.
    /// </summary>
    public void Neem(Waarneming w, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        var item = w.Item.ToString("N");
        var t = nu.ToUnixTimeSeconds();
        foreach (var (provider, waarde) in w.ExterneIds)
        {
            var laatste = JlDatabase.Rijen(v, "SELECT versie, waarde FROM externe_ids WHERE item = $i AND provider = $p ORDER BY versie DESC LIMIT 1",
                ("$i", item), ("$p", provider)).FirstOrDefault();
            if (laatste is not null && (string)laatste[1]! == waarde)
            {
                JlDatabase.Voer(v, "UPDATE externe_ids SET gezien = $t WHERE item = $i AND provider = $p AND versie = $v",
                    ("$t", t), ("$i", item), ("$p", provider), ("$v", laatste[0]));
                continue;
            }

            var versie = laatste is null ? 1 : Convert.ToInt64(laatste[0], CultureInfo.InvariantCulture) + 1;
            JlDatabase.Voer(v, "INSERT INTO externe_ids(item, provider, versie, waarde, zekerheid, gezien) VALUES($i, $p, $v, $w, $z, $t)",
                ("$i", item), ("$p", provider), ("$v", versie), ("$w", waarde), ("$z", laatste is null ? ZekerStabiel : ZekerGewijzigd), ("$t", t));
            Toets(v, item, ProviderPrefix + provider, waarde, laatste?[1] as string, t);
        }

        // shortcut: een provider-ID die bij een verversing verdwijnt, houdt zijn laatste versie; markeren als die echt voorkomt.
        if (w.Soort != "episode" || w.Serie is not { } serie || (w.Seizoen is null && w.Aflevering is null && w.Absoluut is null))
        {
            return;
        }

        var koppeling = Aflevering(w.Seizoen, w.Aflevering, w.Absoluut);
        var vorige = JlDatabase.Rijen(v, "SELECT versie, waarde FROM afleveringen WHERE item = $i ORDER BY versie DESC LIMIT 1", ("$i", item)).FirstOrDefault();
        if (vorige is not null && (string)vorige[1]! == koppeling)
        {
            JlDatabase.Voer(v, "UPDATE afleveringen SET gezien = $t WHERE item = $i AND versie = $v", ("$t", t), ("$i", item), ("$v", vorige[0]));
            return;
        }

        var nieuw = vorige is null ? 1 : Convert.ToInt64(vorige[0], CultureInfo.InvariantCulture) + 1;
        JlDatabase.Voer(v, "INSERT INTO afleveringen(item, versie, serie, waarde, volgorde, zekerheid, gezien) VALUES($i, $v, $s, $w, $o, $z, $t)",
            ("$i", item), ("$v", nieuw), ("$s", serie.ToString("N")), ("$w", koppeling), ("$o", w.Volgorde),
            ("$z", vorige is null ? ZekerStabiel : ZekerGewijzigd), ("$t", t));
        Toets(v, item, Afleveringveld, koppeling, vorige?[1] as string, t);
    });

    // Conflict als de waarneming afwijkt van een correctie, of als een eerder waargenomen waarde verandert.
    private static void Toets(SqliteConnection v, string item, string veld, string waargenomen, string? vorige, long t)
    {
        var correctie = JlDatabase.Scalar(v, "SELECT waarde FROM correcties WHERE item = $i AND veld = $f", ("$i", item), ("$f", veld)) as string;
        var geldend = correctie ?? vorige;
        if (geldend is null || geldend == waargenomen)
        {
            return;
        }

        JlDatabase.Voer(v, "INSERT INTO conflicten(item, veld, waargenomen, vorige, status, gemaakt) VALUES($i, $f, $w, $g, 'open', $t) "
            + "ON CONFLICT(item, veld) WHERE status = 'open' DO UPDATE SET waargenomen = $w",
            ("$i", item), ("$f", veld), ("$w", waargenomen), ("$g", geldend), ("$t", t));
    }

    /// <summary>
    /// Zet of wist (waarde null) een correctie. Een afleveringskoppeling die binnen de serie al bij een ander item hoort,
    /// wordt geweigerd (409 <c>episode_taken</c>): twee bestanden op één aflevering zou kijkgegevens dubbelzinnig maken.
    /// Gebruikt een ander item van de serie alleen de nummering die de nieuwe koppeling mist, dan is een botsing niet uit te
    /// sluiten en moet de koppeling beide nummeringen geven (409 <c>episode_numbering</c>). Alleen items die de server nog
    /// kent tellen mee (<paramref name="bestaat"/>): rijen van verdwenen items blijven staan, maar blokkeren niets.
    /// Een open conflict op hetzelfde veld is daarmee afgehandeld.
    /// </summary>
    public void Corrigeer(Guid item, string veld, string? waarde, Guid? serie, Guid gebruiker, string reden, DateTimeOffset nu, Func<Guid, bool> bestaat) => Db.Transactioneel(v =>
    {
        var id = item.ToString("N");
        var t = nu.ToUnixTimeSeconds();
        if (waarde is null)
        {
            JlDatabase.Voer(v, "DELETE FROM correcties WHERE item = $i AND veld = $f", ("$i", id), ("$f", veld));
        }
        else
        {
            if (veld == Afleveringveld && serie is { } s && Bezet(v, s.ToString("N"), id, waarde, bestaat) is { } botsing)
            {
                throw Fouten.Conflict(botsing);
            }

            JlDatabase.Voer(v, "INSERT INTO correcties(item, veld, waarde, serie, gebruiker, reden, gemaakt) VALUES($i, $f, $w, $s, $g, $r, $t) "
                + "ON CONFLICT(item, veld) DO UPDATE SET waarde = $w, serie = $s, gebruiker = $g, reden = $r, gemaakt = $t",
                ("$i", id), ("$f", veld), ("$w", waarde), ("$s", serie?.ToString("N")), ("$g", gebruiker.ToString("N")), ("$r", reden), ("$t", t));
        }

        JlDatabase.Voer(v, "UPDATE conflicten SET status = 'afgehandeld', afgehandeld = $t, gebruiker = $g, besluit = 'correctie' "
            + "WHERE item = $i AND veld = $f AND status = 'open'", ("$t", t), ("$g", gebruiker.ToString("N")), ("$i", id), ("$f", veld));
    });

    // episode_taken: een geldende koppeling (correctie, anders de laatste waarneming) van een ander, nog bestaand item van
    // dezelfde serie met hetzelfde seizoen+aflevering of hetzelfde absolute nummer. episode_numbering: zo'n item heeft
    // alleen de nummering die de nieuwe koppeling mist, dus een botsing tussen nummeringen is niet uit te sluiten.
    private static string? Bezet(SqliteConnection v, string serie, string item, string waarde, Func<Guid, bool> bestaat)
    {
        var doel = JsonNode.Parse(waarde)!.AsObject();
        var geldend = JlDatabase.Rijen(v, """
            SELECT a.item, COALESCE(c.waarde, a.waarde) FROM afleveringen a
            LEFT JOIN correcties c ON c.item = a.item AND c.veld = 'episode'
            WHERE a.serie = $s AND a.item <> $i AND a.versie = (SELECT MAX(versie) FROM afleveringen b WHERE b.item = a.item)
            UNION SELECT item, waarde FROM correcties WHERE veld = 'episode' AND serie = $s AND item <> $i
            """, ("$s", serie), ("$i", item));
        var anderen = geldend.Where(r => bestaat(Guid.ParseExact((string)r[0]!, "N"))).Select(r => JsonNode.Parse((string)r[1]!)!.AsObject()).ToList();
        var (abs, sz, ep) = (Getal(doel, "absolute"), Getal(doel, "season"), Getal(doel, "episode"));
        if (anderen.Any(k => (abs is not null && Getal(k, "absolute") == abs) || (sz is not null && Getal(k, "season") == sz && Getal(k, "episode") == ep)))
        {
            return "episode_taken";
        }

        return anderen.Any(k => (abs is null && Getal(k, "absolute") is not null && Getal(k, "season") is null)
            || (sz is null && Getal(k, "season") is not null && Getal(k, "absolute") is null)) ? "episode_numbering" : null;
    }

    private static int? Getal(JsonObject o, string naam) => o[naam]?.GetValue<int>();

    /// <summary>Handelt een open conflict af: <c>keep_correction</c> (de correctie blijft) of <c>accept_observed</c> (correctie weg).</summary>
    public JsonObject HandelAf(long id, string besluit, Guid gebruiker, DateTimeOffset nu) => Db.Transactioneel(v =>
    {
        var rij = JlDatabase.Rijen(v, "SELECT item, veld FROM conflicten WHERE id = $id AND status = 'open'", ("$id", id)).FirstOrDefault()
            ?? throw Fouten.NietGevonden();
        var (item, veld) = ((string)rij[0]!, (string)rij[1]!);
        var heeftCorrectie = JlDatabase.Getal(v, "SELECT COUNT(*) FROM correcties WHERE item = $i AND veld = $f", ("$i", item), ("$f", veld)) > 0;
        if (besluit == "keep_correction" && !heeftCorrectie)
        {
            throw Fouten.Conflict("no_correction");
        }

        if (besluit == "accept_observed")
        {
            JlDatabase.Voer(v, "DELETE FROM correcties WHERE item = $i AND veld = $f", ("$i", item), ("$f", veld));
        }

        JlDatabase.Voer(v, "UPDATE conflicten SET status = 'afgehandeld', afgehandeld = $t, gebruiker = $g, besluit = $b WHERE id = $id",
            ("$t", nu.ToUnixTimeSeconds()), ("$g", gebruiker.ToString("N")), ("$b", besluit), ("$id", id));
        return Conflict(v, id);
    });

    /// <summary>Het beeld van één item: geldende waarden met versie, zekerheid en bron, correcties en open conflicten.</summary>
    public JsonObject Beeld(Guid item, string soort) => Db.Met(v =>
    {
        var id = item.ToString("N");
        var correcties = JlDatabase.Rijen(v, "SELECT veld, waarde, reden, gemaakt FROM correcties WHERE item = $i ORDER BY veld", ("$i", id))
            .ToDictionary(r => (string)r[0]!, r => r, StringComparer.Ordinal);
        var ids = new JsonArray();
        foreach (var r in JlDatabase.Rijen(v, "SELECT provider, versie, waarde, zekerheid, gezien FROM externe_ids e WHERE item = $i "
            + "AND versie = (SELECT MAX(versie) FROM externe_ids x WHERE x.item = e.item AND x.provider = e.provider) ORDER BY provider", ("$i", id)))
        {
            var c = correcties.GetValueOrDefault(ProviderPrefix + (string)r[0]!);
            ids.Add(Waarde((string)r[0]!, c is null ? (string)r[2]! : (string)c[1]!, (string)r[2]!, Convert.ToInt64(r[1], CultureInfo.InvariantCulture),
                c is null ? Convert.ToDouble(r[3], CultureInfo.InvariantCulture) : ZekerCorrectie, c is null ? "server" : "beheerder", Convert.ToInt64(r[4], CultureInfo.InvariantCulture)));
        }

        // Een correctie op een provider die de server (nog) niet kent.
        foreach (var (veld, c) in correcties.Where(c => c.Key.StartsWith(ProviderPrefix, StringComparison.Ordinal)
            && !ids.Any(i => i!["provider"]!.GetValue<string>() == c.Key[ProviderPrefix.Length..])))
        {
            ids.Add(Waarde(veld[ProviderPrefix.Length..], (string)c[1]!, null, 0, ZekerCorrectie, "beheerder", null));
        }

        JsonObject? aflevering = null;
        var a = JlDatabase.Rijen(v, "SELECT versie, waarde, volgorde, zekerheid, gezien FROM afleveringen WHERE item = $i ORDER BY versie DESC LIMIT 1", ("$i", id)).FirstOrDefault();
        var ac = correcties.GetValueOrDefault(Afleveringveld);
        if (a is not null || ac is not null)
        {
            var geldend = JsonNode.Parse(ac is not null ? (string)ac[1]! : (string)a![1]!)!.AsObject();
            aflevering = new JsonObject
            {
                ["season"] = Getal(geldend, "season"),
                ["episode"] = Getal(geldend, "episode"),
                ["absolute"] = Getal(geldend, "absolute"),
                ["observed"] = a is null ? null : JsonNode.Parse((string)a[1]!),
                ["order"] = a is null ? null : (string)a[2]!,
                ["version"] = a is null ? 0 : Convert.ToInt64(a[0], CultureInfo.InvariantCulture),
                ["confidence"] = ac is not null ? ZekerCorrectie : Convert.ToDouble(a![3], CultureInfo.InvariantCulture),
                ["source"] = ac is not null ? "beheerder" : "server",
                ["observed_at"] = a is null ? null : Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(a[4], CultureInfo.InvariantCulture))),
            };
        }

        return new JsonObject
        {
            ["item_id"] = item,
            ["kind"] = soort,
            ["external_ids"] = ids,
            ["episode"] = aflevering,
            ["corrections"] = new JsonArray(correcties.Values.Select(c => (JsonNode)new JsonObject
            {
                ["field"] = (string)c[0]!,
                ["value"] = Toon((string)c[0]!, (string)c[1]!),
                ["reason"] = (string)c[2]!,
                ["created_at"] = Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(c[3], CultureInfo.InvariantCulture))),
            }).ToArray()),
            ["conflicts"] = new JsonArray(JlDatabase.Rijen(v, "SELECT id FROM conflicten WHERE item = $i AND status = 'open' ORDER BY id", ("$i", id))
                .Select(r => (JsonNode)Conflict(v, Convert.ToInt64(r[0], CultureInfo.InvariantCulture))).ToArray()),
        };
    });

    /// <summary>De geldende externe ID's per item: de ID's van de server, overschreven door correcties van de beheerder.</summary>
    public Dictionary<Guid, SortedDictionary<string, string>> ExterneIds(IReadOnlyList<(Guid Item, IReadOnlyDictionary<string, string> Server)> items) => Db.Met(v =>
    {
        var uit = new Dictionary<Guid, SortedDictionary<string, string>>();
        foreach (var (item, server) in items)
        {
            // Hoofdletterongevoelig zoals ProviderIds upstream: "Tmdb" van de server en een correctie "tmdb" zijn één sleutel.
            var ids = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in server.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)))
            {
                ids[kv.Key] = kv.Value.Trim();
            }

            foreach (var r in JlDatabase.Rijen(v, "SELECT veld, waarde FROM correcties WHERE item = $i AND veld LIKE 'provider:%'", ("$i", item.ToString("N"))))
            {
                ids[((string)r[0]!)[ProviderPrefix.Length..]] = (string)r[1]!;
            }

            uit[item] = ids;
        }

        return uit;
    });

    /// <summary>Een pagina conflicten (oudste eerst); <paramref name="status"/> open of afgehandeld.</summary>
    public JsonObject Conflicten(string status, long cursor, int limit) => Db.Met(v =>
    {
        var rijen = JlDatabase.Rijen(v, "SELECT id FROM conflicten WHERE status = $s AND id > $c ORDER BY id LIMIT $l",
            ("$s", status), ("$c", cursor), ("$l", limit + 1));
        var pagina = rijen.Take(limit).Select(r => Convert.ToInt64(r[0], CultureInfo.InvariantCulture)).ToList();
        return new JsonObject
        {
            ["items"] = new JsonArray(pagina.Select(id => (JsonNode)Conflict(v, id)).ToArray()),
            ["next_cursor"] = rijen.Count > limit ? pagina[^1].ToString(CultureInfo.InvariantCulture) : null,
        };
    });

    private static JsonObject Conflict(SqliteConnection v, long id)
    {
        var r = JlDatabase.Rijen(v, "SELECT item, veld, waargenomen, vorige, status, gemaakt, afgehandeld, besluit FROM conflicten WHERE id = $id", ("$id", id)).Single();
        var veld = (string)r[1]!;
        return new JsonObject
        {
            ["id"] = id.ToString(CultureInfo.InvariantCulture),
            ["item_id"] = Guid.ParseExact((string)r[0]!, "N"),
            ["field"] = veld,
            ["observed"] = Toon(veld, (string)r[2]!),
            ["current"] = Toon(veld, (string)r[3]!),
            ["status"] = (string)r[4]! == "open" ? "open" : "resolved",
            ["created_at"] = Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[5], CultureInfo.InvariantCulture))),
            ["resolved_at"] = r[6] is null ? null : Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(Convert.ToInt64(r[6], CultureInfo.InvariantCulture))),
            ["decision"] = r[7] as string,
        };
    }

    private static JsonNode? Toon(string veld, string waarde) => veld == Afleveringveld ? JsonNode.Parse(waarde) : JsonValue.Create(waarde);

    private static JsonObject Waarde(string provider, string waarde, string? waargenomen, long versie, double zekerheid, string bron, long? gezien) => new()
    {
        ["provider"] = provider,
        ["value"] = waarde,
        ["observed"] = waargenomen,
        ["version"] = versie,
        ["confidence"] = zekerheid,
        ["source"] = bron,
        ["observed_at"] = gezien is null ? null : Core.Outbox.Outbox.Iso(DateTimeOffset.FromUnixTimeSeconds(gezien.Value)),
    };
}
