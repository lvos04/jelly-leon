using System;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.JellyLeon.Modules.Devices;

/// <summary>Afspeelroutes van module Devices (F5-S1): uitkomsten melden, uitleg per sessie en statistiek.</summary>
[Route("media/v1/playback")]
public sealed class PlaybackController : ControllerBase
{
    private static readonly string[] _methoden = ["DirectPlay", "DirectStream", "Transcode"];
    private static readonly string[] _uitkomsten = ["ok", "stall", "decode_error", "network_error", "unsupported", "user_abort"];
    private readonly IServiceProvider _diensten;

    /// <summary>Initializes a new instance of the <see cref="PlaybackController"/> class.</summary>
    /// <param name="services">De dienstverlener van de server.</param>
    public PlaybackController(IServiceProvider services)
    {
        _diensten = services;
    }

    private DevicesModule Module => (DevicesModule)_diensten.GetService(typeof(DevicesModule))!;

    private TimeProvider Klok => (TimeProvider)_diensten.GetService(typeof(TimeProvider))!;

    /// <summary>Een afspeeluitkomst van het eigen apparaat (E3). Verandert nooit iets aan het afspelen zelf.</summary>
    /// <returns>202 met <c>accepted</c>.</returns>
    [HttpPost("outcomes")]
    [JlRoute("playback.outcomes")]
    public IActionResult Uitkomst()
    {
        var context = JlContext.Van(HttpContext);
        var wie = context.Sessie!;
        var lezer = new BodyLezer(context.Body);
        var sessie = lezer.Tekst("play_session_id", true, 128);
        var item = lezer.Tekst("item_id", true, 64);
        lezer.Tekst("media_source_id", false, 64);
        var methode = Keuze(lezer, "method", true, _methoden);
        var uitkomst = Keuze(lezer, "outcome", true, _uitkomsten);
        var eersteBeeld = NulOfGeheel(lezer, "first_frame_ms");
        var haper = NulOfGeheel(lezer, "stall_ms");
        var terugval = lezer.Node("fallback_from", false) is null ? null : Keuze(lezer, "fallback_from", false, ["DirectPlay", "DirectStream"]);
        var combinatie = Combinatie.Lees(lezer, lezer.Node("combination", false));
        var bandbreedte = NulOfGeheel(lezer, "bitrate_test_kbps");
        lezer.Klaar();
        var apparaat = wie.ApparaatId ?? throw Fouten.Verboden("device_required");
        var regels = Module.MeldClientUitkomst(wie.GebruikerId!.Value, apparaat, new ClientUitkomst(sessie!, item!, Intern(methode!), uitkomst!, eersteBeeld, haper,
            terugval is null ? null : Intern(terugval), combinatie, bandbreedte), Klok.GetUtcNow());
        return new JlResult(202, new JsonObject { ["accepted"] = true, ["rule_changes"] = regels });
    }

    /// <summary>Waarom een sessie zo werd afgespeeld (E5): eigen sessie of beheerder.</summary>
    /// <param name="playSessionId">De PlaySessionId van de server.</param>
    /// <returns>De uitleg.</returns>
    [HttpGet("sessions/{playSessionId}/explain")]
    [JlRoute("playback.explain")]
    public IActionResult Uitleg([FromRoute] string playSessionId)
    {
        if (string.IsNullOrEmpty(playSessionId) || playSessionId.Length > 128)
        {
            throw Fouten.NietGevonden();
        }

        var wie = JlContext.Van(HttpContext).Sessie!;
        return JlResult.Ok(Module.Uitleg(playSessionId, wie.ApparaatId, wie.GebruikerId, wie.IsBeheerder && !wie.IsKid));
    }

    /// <summary>Tellingen per client, apparaat of combinatie (E13, beheer).</summary>
    /// <returns>De groepen in het venster.</returns>
    [HttpGet("stats")]
    [JlRoute("playback.stats")]
    public IActionResult Statistiek()
    {
        var nu = Klok.GetUtcNow();
        var tot = Tijd("to") ?? nu;
        var van = Tijd("from") ?? tot.AddDays(-30);
        var groep = Request.Query["group_by"].ToString();
        groep = groep.Length == 0 ? "client" : groep;
        if (groep is not ("client" or "device" or "combination"))
        {
            throw Fouten.Validatie(("group_by", "enum", "Kies client, device of combination; apparaatklasse en rol komen met B03-068."));
        }

        if (van >= tot || (tot - van).TotalDays > 366)
        {
            throw Fouten.Validatie(("from", "bereik", "Het venster loopt van from tot to en is hooguit 366 dagen."));
        }

        return JlResult.Ok(Module.Statistiek(van, tot, groep));
    }

    private static string Intern(string methode) => methode switch
    {
        "Transcode" => "transcode",
        "DirectStream" => "direct_stream",
        _ => "direct_play",
    };

    private static string? Keuze(BodyLezer lezer, string naam, bool verplicht, string[] toegestaan)
    {
        var waarde = lezer.Tekst(naam, verplicht, 32);
        if (waarde is not null && !toegestaan.Contains(waarde, StringComparer.Ordinal))
        {
            lezer.Fout(naam, "enum", "Kies uit " + string.Join(", ", toegestaan) + ".");
            return null;
        }

        return waarde;
    }

    private static int? NulOfGeheel(BodyLezer lezer, string naam) =>
        lezer.Node(naam, false) is null ? null : lezer.Geheel(naam, false, 0, 86_400_000);

    private DateTimeOffset? Tijd(string naam)
    {
        var waarde = Request.Query[naam].ToString();
        if (waarde.Length == 0)
        {
            return null;
        }

        if (!DateTimeOffset.TryParse(waarde, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var tijd))
        {
            throw Fouten.Validatie((naam, "formaat", "Verwacht een ISO-8601-tijd."));
        }

        return tijd;
    }
}
