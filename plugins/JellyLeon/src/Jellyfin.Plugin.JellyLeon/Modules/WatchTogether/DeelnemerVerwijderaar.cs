using System.Threading;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Controller.SyncPlay.Requests;

namespace Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;

/// <summary>
/// E8 (B03-022): de enige plek waar de module zelf een upstream-LeaveGroup maakt, voor één sessie van een deelnemer die de
/// eigenaar of een beheerder uit de groep haalt. Upstream meldt het vertrek zoals bij een gewone Leave. De analyzer staat
/// een zelfgemaakt verzoek alleen hier en alleen voor LeaveGroup toe (ADR-0032, ADR-0046).
/// </summary>
internal static class DeelnemerVerwijderaar
{
    public static void Verwijder(ISyncPlayManager inner, SessionInfo sessie) =>
        inner.LeaveGroup(sessie, new LeaveGroupRequest(), CancellationToken.None);
}
