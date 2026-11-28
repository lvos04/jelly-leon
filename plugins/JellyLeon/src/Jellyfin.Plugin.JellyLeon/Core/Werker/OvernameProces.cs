using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Jellyfin.Plugin.JellyLeon.Core.Werker;

/// <summary>Uitkomst van één toolproces: de exitcode (<c>null</c> bij tijdslimiet) en de slotregel van stdout.</summary>
internal sealed record ProcesUitkomst(int? Exitcode, string? Slotregel);

/// <summary>Start de overnametool uit de image (ADR-0036); vervangbaar in tests.</summary>
internal interface IOvernameProces
{
    /// <summary>Draait <c>python -I -B -m emby_overname</c> met deze argumenten in de vaste werkmap. Gooit niet bij een exitcode.</summary>
    Task<ProcesUitkomst> DraaiAsync(IReadOnlyList<string> argumenten, TimeSpan tijdslimiet, CancellationToken annulering);
}

/// <summary>
/// De processtarter van de overname (ADR-0036, kop "Toegang, proces en opslag"): vast interpreterpad uit de alleen-lezen
/// image, een lijst van argumenten zonder shell, een vaste werkmap, een minimale omgeving en een tijdslimiet. Stderr wordt
/// gelezen en weggegooid: ruwe procesuitvoer komt nooit in een antwoord of log. Het slot (één run tegelijk) houdt de
/// aanroeper vast tot deze methode terugkeert; bij een tijdslimiet keert ze pas terug als de procesboom is geëindigd.
/// </summary>
internal sealed class OvernameProces : IOvernameProces
{
    public const string Interpreter = "/opt/jelly-leon/python/bin/python3";

    private const int MaxRegel = 1 << 20;

    private readonly string _werkmap;
    private readonly string _programma;
    private readonly string[] _voorvoegsel;

    public OvernameProces(string werkmap)
        : this(werkmap, Interpreter, ["-I", "-B", "-m", "emby_overname"])
    {
    }

    /// <summary>Initializes a new instance of the <see cref="OvernameProces"/> class met een ander programma (alleen tests).</summary>
    internal OvernameProces(string werkmap, string programma, string[] voorvoegsel)
    {
        _werkmap = werkmap;
        _programma = programma;
        _voorvoegsel = voorvoegsel;
    }

    /// <summary>De vaste Nederlandse melding bij een exitcode (ADR-0036, kop "Doelcontrole en meldingen").</summary>
    public static string Melding(int? exitcode) => exitcode switch
    {
        null or >= 128 => "Run onderbroken. Controleer de stand van de run voordat u hervat.",
        0 => "Stap voltooid. Bekijk de uitkomst.",
        2 => "De invoer is ongeldig. Controleer de ingevulde velden.",
        3 => "Het akkoord ontbreekt, is onvolledig of hoort bij een ander rapport. Open het juiste rapport en bevestig elk verschil.",
        4 => "Het plan is gewijzigd. Start een nieuwe proefrun en beoordeel het nieuwe plan.",
        5 => "De verbinding met een mediaserver is mislukt. Controleer de verbinding en de stand van de run voordat u hervat.",
        6 => "De controle is mislukt. Bekijk de open punten in het rapport. De overstap is geblokkeerd.",
        7 => "Een sleutel ontbreekt of het sleutelbestand is onvoldoende afgeschermd. Controleer de sleutelinstellingen.",
        8 => "De tool heeft een verzoek buiten de toegestane routes geweigerd. De run is gestopt.",
        9 => "Overname gestopt. Het doel is niet bevestigd als Jellyfin of is gelijk aan de bron. Er is niets in de mediaservers geschreven. Controleer de doelinstelling.",
        _ => "De tool stopte onverwacht. Controleer de stand van de run.",
    };

    public async Task<ProcesUitkomst> DraaiAsync(IReadOnlyList<string> argumenten, TimeSpan tijdslimiet, CancellationToken annulering)
    {
        var start = new ProcessStartInfo(_programma)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = _werkmap,
        };
        foreach (var argument in (string[])[.. _voorvoegsel, .. argumenten])
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment.Clear();
        start.Environment["PATH"] = "/usr/bin:/bin";
        start.Environment["LANG"] = "C.UTF-8";

        using var proces = Process.Start(start) ?? throw new IOException("De overnametool startte niet.");
        proces.StandardInput.Close();
        var slot = LeesSlotregel(proces.StandardOutput);
        var weg = proces.StandardError.BaseStream.CopyToAsync(Stream.Null, CancellationToken.None);
        using var limiet = CancellationTokenSource.CreateLinkedTokenSource(annulering);
        limiet.CancelAfter(tijdslimiet);
        try
        {
            await proces.WaitForExitAsync(limiet.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try
            {
                proces.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // Het proces was net zelf geëindigd.
            }

            await proces.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            await Task.WhenAll(slot, weg).ConfigureAwait(false);
            return new ProcesUitkomst(null, null);
        }

        await Task.WhenAll(slot, weg).ConfigureAwait(false);
        return new ProcesUitkomst(proces.ExitCode, await slot.ConfigureAwait(false));
    }

    private static async Task<string?> LeesSlotregel(StreamReader uit)
    {
        string? laatste = null;
        while (await uit.ReadLineAsync().ConfigureAwait(false) is { } regel)
        {
            if (regel.Length > 0)
            {
                laatste = regel.Length <= MaxRegel ? regel : null;
            }
        }

        return laatste;
    }
}
