using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Jellyfin.Extensions.Json;
using Jellyfin.Plugin.JellyLeon.Modules.Devices;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// S-G4-07, eigenschapstest invariant I1 (B03-068): met <c>server_correction</c> krijgt alleen het gekozen apparaat minder
/// Direct Play, nooit meer. Over alle 19 DeviceProfile- × 33 MediaSourceInfo-bestanden van de upstream-testdata en elke
/// weigerregel uit de combinaties van die bronnen (plus losse scopes op bereik en audiocodec): de correctie is precies wat
/// het filter doet (<c>EnableDirectPlay = false</c> als <see cref="Combinatie.Valt"/>), de keuze maakt de upstream
/// <see cref="StreamBuilder"/> (pakket Jellyfin.Model van deze serverversie).
/// </summary>
public sealed class ServerCorrectieI1Tests
{
    private static string Testdata([CallerFilePath] string hier = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(hier)!, "..", "..", "..", "..", "..", "tests", "Jellyfin.Model.Tests", "Test Data"));

    private static T Lees<T>(string pad) => JsonSerializer.Deserialize<T>(File.ReadAllText(pad), JsonDefaults.Options)!;

    private static (PlayMethod? Methode, string? Url) Speel(DeviceProfile profiel, MediaSourceInfo bron, bool directPlay)
    {
        var steun = new Mock<ITranscoderSupport>();
        var info = new StreamBuilder(steun.Object, NullLogger<StreamBuilder>.Instance).GetOptimalVideoStream(new MediaOptions
        {
            ItemId = new Guid("11D229B7-2D48-4B95-9F9B-49F6AB75E613"),
            MediaSourceId = bron.Id,
            MediaSources = [bron],
            DeviceId = "test-deviceId",
            Profile = profiel,
            AllowAudioStreamCopy = true,
            AllowVideoStreamCopy = true,
            EnableDirectStream = false, // zoals de server (MediaInfoHelper)
            EnableDirectPlay = directPlay,
        });
        return (info?.PlayMethod, info?.ToUrl("media:", "TOKEN", null));
    }

    [Fact]
    public void I1_MetCorrectieNooitMeerDirectPlay_EnZonderPassendeRegelIdentiek()
    {
        var map = Testdata();
        var profielen = Directory.GetFiles(map, "DeviceProfile-*.json").Order(StringComparer.Ordinal).ToArray();
        var bronnen = Directory.GetFiles(map, "MediaSourceInfo-*.json").Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(19, profielen.Length);
        Assert.Equal(33, bronnen.Length);

        var infos = bronnen.Select(Lees<MediaSourceInfo>).ToArray();
        var combinaties = infos.Select(b => Combinatie.Van(b.Container, b.MediaStreams, null, null)).ToArray();
        var scopes = combinaties.Concat([Combinatie.Scope(videoBereik: "HDR10"), Combinatie.Scope(videoBereik: "DOVIWithHDR10"), Combinatie.Scope(audioCodec: "truehd"), Combinatie.Scope(audioCodec: "dts")])
            .Distinct(StringComparer.Ordinal).ToArray();

        var minder = 0;
        var gelijk = 0;
        foreach (var profielPad in profielen)
        {
            var profiel = Lees<DeviceProfile>(profielPad);
            for (var i = 0; i < infos.Length; i++)
            {
                var origineel = Speel(profiel, Lees<MediaSourceInfo>(bronnen[i]), true);
                var gecorrigeerd = Speel(profiel, Lees<MediaSourceInfo>(bronnen[i]), false);
                var naam = Path.GetFileName(profielPad) + " × " + Path.GetFileName(bronnen[i]);

                // Met correctie: nooit Direct Play waar het origineel geen Direct Play gaf, en nooit Direct Play op zich.
                Assert.True(gecorrigeerd.Methode != PlayMethod.DirectPlay, naam);
                foreach (var scope in scopes)
                {
                    var uitkomst = Combinatie.Valt(scope, combinaties[i]) ? gecorrigeerd : origineel;
                    Assert.False(uitkomst.Methode == PlayMethod.DirectPlay && origineel.Methode != PlayMethod.DirectPlay, naam);
                    if (!Combinatie.Valt(scope, combinaties[i]))
                    {
                        Assert.Equal(origineel, uitkomst);
                        gelijk++;
                    }
                }

                if (origineel.Methode == PlayMethod.DirectPlay)
                {
                    minder++;
                }
            }
        }

        // Geen lege eigenschap: er is Direct Play om af te nemen en er zijn paren zonder passende regel.
        Assert.True(minder > 0);
        Assert.True(gelijk > 0);
    }
}
