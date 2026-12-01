using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.JellyLeon.Core.MediaGuard;

/// <summary>
/// Wat MediaGuard over ondertitels zegt (S-G3-07, F3.3.7 regels 3 en 4): alleen de velden van de witte lijst, onveranderlijk,
/// alleen in het geheugen. Alles behalve <see cref="MgStatus.Ok"/> betekent "MediaGuard: onbekend": geen uitspraak.
/// </summary>
/// <param name="Status">Ok alleen als beleid, werklijst en bron alle drie gelezen zijn.</param>
/// <param name="Reden">Een vast woord, nooit inhoud van MediaGuard.</param>
/// <param name="GemetenOp">Het moment van de meting.</param>
/// <param name="NlGewenst"><c>audio.nl_subtitles_wanted</c>; null = het veld ontbrak (telt als gewenst).</param>
/// <param name="Bron"><c>subtitles.source</c> van MediaGuard; null = MediaGuard heeft geen ondertitelbron.</param>
/// <param name="ZochtOp">Per provider-ID (hoofdletters) het laatste <c>searched_at</c>. In v1 altijd leeg: provider_id is een intern arr-ID; koppelen via /library is VERSIE 2.</param>
internal sealed record MgOndertitels(
    MgStatus Status,
    string Reden,
    DateTimeOffset? GemetenOp,
    bool? NlGewenst,
    string? Bron,
    IReadOnlyDictionary<string, DateTimeOffset> ZochtOp)
{
    public static MgOndertitels Zonder(MgStatus status, string reden, DateTimeOffset? gemetenOp = null) =>
        new(status, reden, gemetenOp, null, null, new Dictionary<string, DateTimeOffset>());
}
