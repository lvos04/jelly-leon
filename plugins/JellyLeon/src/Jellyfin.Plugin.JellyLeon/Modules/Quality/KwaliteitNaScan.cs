using System;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.JellyLeon.Modules.Quality;

/// <summary>Na elke bibliotheekscan van Jellyfin: de nieuwe bestanden in de wachtrij en niveau 0 voor items zonder dekking (B03-051).</summary>
internal sealed class KwaliteitNaScan(QualityDienst dienst) : ILibraryPostScanTask
{
    public Task Run(IProgress<double> progress, CancellationToken cancellationToken)
    {
        dienst.NaScan(cancellationToken);
        progress.Report(100);
        return Task.CompletedTask;
    }
}
