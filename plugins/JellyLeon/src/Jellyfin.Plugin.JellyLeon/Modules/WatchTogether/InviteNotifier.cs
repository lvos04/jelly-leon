using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;

/// <summary>
/// De enige plek die een systeembericht (DisplayMessage met lege controllingSessionId) stuurt (F1.4.2). De analyzer weigert
/// SendMessageCommand en elk ander Send-commando op elke andere plek (ADR-0032, ADR-0046).
/// </summary>
internal sealed class InviteNotifier(ISessionManager sessies, ILogger<InviteNotifier> log)
{
    /// <summary>Meldt één nieuwe uitnodiging aan de actieve sessies van de genodigde; hooguit één keer per uitnodiging.</summary>
    /// <param name="genodigde">Gebruikers-ID van de genodigde.</param>
    /// <param name="uitnodiger">Weergavenaam van wie uitnodigt.</param>
    /// <returns>Het aantal sessies dat het bericht kreeg.</returns>
    public Task<int> Meld(Guid genodigde, string uitnodiger) =>
        Stuur(genodigde, uitnodiger + " nodigt je uit voor Watch Together. Open SyncPlay om deel te nemen.");

    /// <summary>B03-023: zegt een kind dat het buiten zijn toegangstijden uit de groep is gehaald. Zonder titel of groepsnaam.</summary>
    /// <param name="kind">Gebruikers-ID van het kind.</param>
    /// <returns>Het aantal sessies dat het bericht kreeg.</returns>
    public Task<int> MeldBuitenToegangstijd(Guid kind) =>
        Stuur(kind, "Je kijktijd is voorbij. Je bent uit de Watch Together-groep gehaald.");

    private async Task<int> Stuur(Guid gebruiker, string tekst)
    {
        var aantal = 0;
        foreach (var id in sessies.Sessions.Where(s => s.UserId == gebruiker).Select(s => s.Id).ToArray())
        {
            try
            {
                await sessies.SendMessageCommand(string.Empty, id, new MessageCommand
                {
                    Header = "Watch Together",
                    Text = tekst,
                    TimeoutMs = 15000,
                }, CancellationToken.None).ConfigureAwait(false);
                aantal++;
            }
            catch (Exception fout) when (fout is InvalidOperationException or ArgumentException or ObjectDisposedException)
            {
                // Een sessie zonder melding is geen fout: de uitnodiging staat in de lijst en in SyncPlay.
                log.LogInformation("Watch Together kon een melding niet aan een sessie sturen.");
            }
        }

        return aantal;
    }
}
