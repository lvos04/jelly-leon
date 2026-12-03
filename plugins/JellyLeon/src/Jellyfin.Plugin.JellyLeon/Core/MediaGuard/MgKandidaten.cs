using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.JellyLeon.Core.MediaGuard;

/// <summary>
/// Waar de kandidaat-items van MediaGuard voor een Jelly Leon-item vandaan komen (alleen bij een herstelverzoek, nooit in een scanlus).
/// MediaGuard biedt daarvoor nog geen opzoeking op extern ID of pad (Δ-MG-5); tot dan is de standaard "geen kandidaten".
/// </summary>
internal interface IMgKandidaten
{
    Task<IReadOnlyList<MgKandidaat>> ZoekAsync(Guid item, CancellationToken annulering);
}

/// <summary>De standaard: geen kandidaten, dus geen koppeling en geen aanroep.</summary>
internal sealed class GeenMgKandidaten : IMgKandidaten
{
    public Task<IReadOnlyList<MgKandidaat>> ZoekAsync(Guid item, CancellationToken annulering) => Task.FromResult<IReadOnlyList<MgKandidaat>>([]);
}
