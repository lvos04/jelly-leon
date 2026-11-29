using System.IO;

namespace Jellyfin.Plugin.JellyLeon.Core.Storage;

/// <summary>Vrije ruimte op het volume van een pad (alleen lezen; in de opslaglaag vanwege analyzer JL0002).</summary>
internal static class Schijfruimte
{
    /// <summary>Vrije bytes voor het eerste bestaande pad vanaf <paramref name="pad"/> omhoog.</summary>
    public static long Vrij(string pad)
    {
        var map = new DirectoryInfo(pad);
        while (!map.Exists && map.Parent is { } ouder)
        {
            map = ouder;
        }

        return new DriveInfo(map.FullName).AvailableFreeSpace;
    }
}
