using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.JellyLeon.Core.MediaGuard;

/// <summary>Een MediaGuard-item en de sleutels (bijvoorbeeld <c>tvdb_id</c>, <c>season_episode</c>, <c>path_suffix</c>) waarop het met het Jelly Leon-item overeenkomt.</summary>
internal sealed record MgKandidaat(long Id, IReadOnlyCollection<string> Overeenkomsten);

/// <summary>Uitkomst van het koppelen: <see cref="Reden"/> is <c>null</c> bij een koppeling, anders <c>no_matching_mg_item</c> of <c>ambiguous_mg_item</c>.</summary>
internal sealed record MgKoppelUitkomst(MgKandidaat? Gekoppeld, string? Reden);

/// <summary>
/// Koppelt een Jelly Leon-item aan een MediaGuard-item (plan RK6): alleen als precies één kandidaat op minstens twee sleutels
/// overeenkomt. Bij twijfel (meerdere sterke kandidaten, of alleen zwakke) geen koppeling en dus geen actie.
/// </summary>
internal static class MgKoppeling
{
    public const int MinSleutels = 2;

    public static MgKoppelUitkomst Bepaal(IReadOnlyCollection<MgKandidaat> kandidaten)
    {
        var sterk = kandidaten.Where(k => k.Overeenkomsten.Distinct().Count() >= MinSleutels).ToList();
        return sterk.Count == 1
            ? new MgKoppelUitkomst(sterk[0], null)
            : new MgKoppelUitkomst(null, kandidaten.Count == 0 ? "no_matching_mg_item" : "ambiguous_mg_item");
    }
}
