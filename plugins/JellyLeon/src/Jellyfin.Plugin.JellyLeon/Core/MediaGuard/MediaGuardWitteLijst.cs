using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Jellyfin.Plugin.JellyLeon.Core.MediaGuard;

/// <summary>Eén toegestane MediaGuard-route met de velden die Jelly Leon eruit mag overnemen.</summary>
/// <param name="Id">Vaste naam van de route binnen de plugin.</param>
/// <param name="Methode">HTTP-methode; alleen GET, plus het niet-muterende POST van <c>audio/inspect</c>.</param>
/// <param name="Pad">Het pad bij MediaGuard.</param>
/// <param name="Velden">Veldenwitte lijst: paden met punten, <c>[]</c> voor "elk element". Leeg = nog niet bruikbaar.</param>
/// <param name="Sjabloon">Alleen bij een route met <c>{id}</c>: het object van de lijst waaruit <see cref="MetId"/> haar maakte.</param>
internal sealed record MgRoute(string Id, string Methode, string Pad, IReadOnlyList<string> Velden, MgRoute? Sjabloon = null)
{
    /// <summary>Een route zonder veldenlijst staat wel op de routewitte lijst, maar wordt nog niet aangeroepen.</summary>
    public bool Bruikbaar => Velden.Count > 0;

    /// <summary>Deze route met een positief getal op de plaats van <c>{id}</c>; alleen voor een route van de lijst met <c>{id}</c>.</summary>
    public MgRoute MetId(long id) => Sjabloon is null && Pad.Contains("{id}", StringComparison.Ordinal) && id > 0
        ? this with { Pad = Pad.Replace("{id}", id.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal), Sjabloon = this }
        : throw new ArgumentOutOfRangeException(nameof(id), "Alleen een positief ID in een route met {id}.");
}

/// <summary>
/// De route- en veldenwitte lijst van de ene MediaGuard-viewerclient (B03-009, contract 1.3 §2.3, plan §10.5). Alles wat
/// hier niet staat bestaat voor Jelly Leon niet: geen andere route, geen ander veld. <c>sessions</c>, <c>hold.reason</c>,
/// <c>actions</c>, <c>tests</c> en <c>last</c> staan er bewust niet in (die zeggen wie wat kijkt). F6 (S-G4-17, BOUWPLAN
/// F6.10) leest daarnaast de noodstop, de bestanden in encode of verificatie, <c>recovery.committed</c> en het vervangen
/// bestand van die transactie; <c>mediaserver/status</c> gebruikt F6 niet.
/// </summary>
internal static class MediaGuardWitteLijst
{
    public static readonly MgRoute AuthMe = new("auth.me", "GET", "/api/v1/auth/me", ["role"]);

    public static readonly MgRoute AppStatus = new("app.status", "GET", "/api/v1/app/status", ["encoder.reachable", "encoder.lanes[].lane", "encoder.lanes[].running", "encoder.lanes[].slots", "encoder.lanes[].paused"]);

    /// <summary>
    /// De koppelstatus (G8, B03-064): voor de koppelcontrole alleen deze vier velden. De ondertitelvelden van
    /// <see cref="MediaserverStatus"/> leest de client alleen als module Subtitles aan staat (S-G3-07).
    /// </summary>
    public static readonly IReadOnlyList<string> KoppelVelden = ["kind", "url", "connected", "hold.active"];

    public static readonly MgRoute MediaserverStatus = new("mediaserver.status", "GET", "/api/v1/mediaserver/status", [.. KoppelVelden, "subtitles.source", "subtitles.nl_wanted", "subtitles.nl_auto", "subtitles.missing"]);

    /// <summary>De bronnen van MediaGuard (B03-064, elke 5 minuten): plekken per baan, CPU-aandeel en stille uren; niets over bestanden of kijkers.</summary>
    public static readonly MgRoute EncodingResources = new("encoding.resources", "GET", "/api/v1/encoding/resources",
        ["encoder_reachable", "cpu_percent", "desired.cpu_workers", "desired.gpu_workers", "desired.quiet_start", "desired.quiet_end"]);

    /// <summary>De mogelijkheden van de encoder (B03-064, bij de start): welke render-node MediaGuard gebruikt en of zijn GPU-baan aan staat (G7).</summary>
    public static readonly MgRoute EncodingCapabilities = new("encoding.capabilities", "GET", "/api/v1/encoding/capabilities",
        ["available", "capabilities.render_node.path", "capabilities.lanes.gpu.enabled"]);

    /// <summary>De noodstop van MediaGuard (G6d): actief = geen nieuwe analyse.</summary>
    public static readonly MgRoute Status = new("status", "GET", "/api/v1/status", ["emergency_stop.active"]);

    /// <summary>Bestanden in encode of verificatie (F6.10), één route per status; het pad blijft alleen als hash in het geheugen.</summary>
    public static readonly IReadOnlyList<MgRoute> EncodingJobs = [.. new[] { "running", "verifying", "handing_off" }.Select(status =>
        new MgRoute("encoding.jobs." + status, "GET", "/api/v1/encoding/jobs?status=" + status + "&limit=50", ["items[].source_path", "items[].status"]))];

    /// <summary>De laatste events van MediaGuard; alleen ID, onderwerp en transactie-ID.</summary>
    public static readonly MgRoute EventsRecent = new("events.recent", "GET", "/api/v1/events/recent?limit=100", ["items[].id", "items[].topic", "items[].payload.transaction_id"]);

    /// <summary>Eén vervangtransactie (na <c>recovery.committed</c>): alleen het eindpad, alleen in het geheugen.</summary>
    public static readonly MgRoute RecoveryTransaction = new("recovery.transaction", "GET", "/api/v1/recovery/transactions/{id}", ["final_path"]);

    /// <summary>
    /// Is Nederlands gewenst (S-G3-07, F3.3.7 regel 3)? Alleen het ene veld. shortcut: het beleid zonder item-parameters (het
    /// algemene beleid); per serie of film volgt als Δ-MG-5 per-item beleid levert.
    /// </summary>
    /// <summary>
    /// De vrijgavecontrole van MediaGuard per quarantaine-item (S-G3-12, B03-052): alleen de transactie, de status, het moment en per
    /// controle de naam en de uitkomst. Een doorstane volledige decode na de vervanging maakt niveau 2 voor dat bestand overbodig.
    /// </summary>
    public static readonly MgRoute QuarantaineLijst = new("quarantine.list", "GET", "/api/v1/quarantine?limit=200",
        ["items[].transaction_id", "items[].release_check.status", "items[].release_check.checked_at", "items[].release_check.checks[].name", "items[].release_check.checks[].passed"]);

    public static readonly MgRoute PolicyEffective = new("policy.effective", "GET", "/api/v1/policy/effective", ["config.audio.nl_subtitles_wanted"]);

    /// <summary>
    /// De werklijst "NL ontbreekt" met het moment waarop MediaGuard zocht (S-G3-07, F3.10). Een <c>title</c> staat er bewust
    /// niet in: de koppeling loopt via het provider-ID.
    /// </summary>
    public static readonly MgRoute SubtitlesMissing = new("mediaserver.subtitles.missing", "GET", "/api/v1/mediaserver/subtitles/missing?limit=1000",
        ["items[].key", "items[].instance_id", "items[].media_kind", "items[].provider_id", "items[].source", "items[].searched_at"]);

    /// <summary>
    /// De DV-afspeelbevestigingen van MediaGuard (S-G4-42, alleen lezen, nooit het POST-broertje): alleen de keten en het DV-profiel;
    /// een notitie of de naam van wie bevestigde (<c>note</c>, <c>confirmed_by</c>) staat er bewust niet in.
    /// </summary>
    public static readonly MgRoute DvBevestigingen = new("dv.playback_confirmations", "GET", "/api/v1/dolby-vision/playback-confirmations",
        ["items[].client", "items[].server", "items[].container", "items[].codec", "items[].dv_profile"]);

    /// <summary>Alle routes van de witte lijst. De routes zonder veldenlijst krijgen die van de module die ze nodig heeft.</summary>
    public static readonly IReadOnlyList<MgRoute> Alle =
    [
        AuthMe,
        AppStatus,
        MediaserverStatus,
        Status,
        .. EncodingJobs,
        EventsRecent,
        RecoveryTransaction,
        QuarantaineLijst,
        EncodingResources,
        EncodingCapabilities,
        SubtitlesMissing,
        PolicyEffective,
        DvBevestigingen,
        new("audio.inspect", "POST", "/api/v1/audio/inspect", []),
    ];

    /// <summary>
    /// Staat deze route (zelfde object, dus zelfde methode en pad) op de witte lijst? Een route uit <see cref="MgRoute.MetId"/>
    /// telt alleen als haar sjabloon op de lijst staat en het pad precies het sjabloon met cijfers op de plaats van <c>{id}</c> is.
    /// </summary>
    public static bool Bevat(MgRoute route) => Alle.Any(r => ReferenceEquals(r, route))
        || (route.Sjabloon is { } s && Alle.Any(r => ReferenceEquals(r, s)) && route.Id == s.Id && route.Methode == s.Methode
            && ReferenceEquals(route.Velden, s.Velden) && MetCijfers(s.Pad, route.Pad));

    private static bool MetCijfers(string sjabloon, string pad)
    {
        var plek = sjabloon.IndexOf("{id}", StringComparison.Ordinal);
        if (plek < 0 || pad.Length <= sjabloon.Length - 4 || !pad.StartsWith(sjabloon[..plek], StringComparison.Ordinal) || !pad.EndsWith(sjabloon[(plek + 4)..], StringComparison.Ordinal))
        {
            return false;
        }

        var midden = pad[plek..^(sjabloon.Length - plek - 4)];
        return midden.Length is > 0 and <= 19 && midden[0] != '0' && midden.All(char.IsAsciiDigit);
    }

    /// <summary>
    /// Neemt uit een ruw antwoord alleen de velden van de witte lijst over. Alleen enkelvoudige waarden (tekst, getal,
    /// waar/onwaar) komen mee; een object of lijst op de plek van een blad vervalt, zodat er nooit een hele tak meelift.
    /// </summary>
    public static JsonObject Filter(JsonNode? ruw, IReadOnlyList<string> velden)
    {
        var uit = new JsonObject();
        foreach (var veld in velden)
        {
            Neem(ruw, uit, veld.Split('.'), 0);
        }

        return uit;
    }

    private static void Neem(JsonNode? bron, JsonObject doel, string[] delen, int index)
    {
        if (bron is not JsonObject bronObject)
        {
            return;
        }

        var deel = delen[index];
        var lijst = deel.EndsWith("[]", StringComparison.Ordinal);
        var naam = lijst ? deel[..^2] : deel;
        if (!bronObject.TryGetPropertyValue(naam, out var waarde) || waarde is null)
        {
            return;
        }

        if (lijst)
        {
            if (waarde is not JsonArray bronLijst || index == delen.Length - 1)
            {
                return;
            }

            if (doel[naam] is not JsonArray doelLijst)
            {
                doelLijst = [];
                doel[naam] = doelLijst;
            }

            for (var i = 0; i < bronLijst.Count; i++)
            {
                if (doelLijst.Count <= i)
                {
                    doelLijst.Add(new JsonObject());
                }

                Neem(bronLijst[i], doelLijst[i]!.AsObject(), delen, index + 1);
            }

            return;
        }

        if (index == delen.Length - 1)
        {
            if (waarde is JsonValue blad && blad.GetValueKind() is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False)
            {
                doel[naam] = blad.DeepClone();
            }

            return;
        }

        if (waarde is not JsonObject)
        {
            return;
        }

        if (doel[naam] is not JsonObject doelObject)
        {
            doelObject = new JsonObject();
            doel[naam] = doelObject;
        }

        Neem(waarde, doelObject, delen, index + 1);
    }
}
