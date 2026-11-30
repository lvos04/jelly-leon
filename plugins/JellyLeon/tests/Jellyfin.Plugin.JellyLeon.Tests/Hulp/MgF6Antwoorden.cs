using System;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;

namespace Jellyfin.Plugin.JellyLeon.Tests.Hulp;

/// <summary>De rustige standaardantwoorden van de F6-leesroutes (S-G4-17) voor een nagebootste MediaGuard: geen noodstop, niets in encode, geen events.</summary>
internal static class MgF6Antwoorden
{
    public static string? Standaard(MgRoute route) => route.Id switch
    {
        "status" => """{"emergency_stop":{"active":false}}""",
        "events.recent" => "[]",
        _ when route.Id.StartsWith("encoding.jobs.", StringComparison.Ordinal) => "[]",
        _ => null,
    };
}
