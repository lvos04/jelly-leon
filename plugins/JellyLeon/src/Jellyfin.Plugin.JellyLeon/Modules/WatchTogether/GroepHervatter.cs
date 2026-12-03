using System.Threading;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Controller.SyncPlay.PlaybackRequests;

namespace Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;

/// <summary>
/// B03-025 route 1: de enige plek waar de module zelf een afspeelverzoek maakt, een <see cref="UnpauseGroupRequest"/> namens
/// een deelnemer die klaar is; precies wat upstream na de groepswacht van 30 s doet (UG-F1-3). De analyzer staat hier alleen
/// dit verzoek toe; een IgnoreWait-verzoek kan de module nergens maken (ADR-0032).
/// </summary>
internal static class GroepHervatter
{
    public static void Hervat(ISyncPlayManager inner, SessionInfo namens) =>
        inner.HandleRequest(namens, new UnpauseGroupRequest(), CancellationToken.None);
}
