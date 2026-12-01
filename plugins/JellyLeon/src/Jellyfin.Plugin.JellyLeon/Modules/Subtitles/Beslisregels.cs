using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Jellyfin.Plugin.JellyLeon.Core.MediaGuard;

namespace Jellyfin.Plugin.JellyLeon.Modules.Subtitles;

/// <summary>Wat de beslisregel over één item moet weten. Alles komt uit de inventaris, MediaGuard of de server; niets uit een gebruikersinvoer.</summary>
/// <param name="Sporen">De sporen van het item.</param>
/// <param name="Mg">De ondertitelmeting van MediaGuard (kan onbekend zijn).</param>
/// <param name="ProviderIds">De provider-ID's van het item, voor de koppeling met de werklijst van MediaGuard.</param>
/// <param name="InBibliotheekSinds">Sinds wanneer het item in de bibliotheek staat.</param>
/// <param name="ActieveSessie">Er wordt nu naar dit item gekeken.</param>
/// <param name="GebruikerVraagt">Een gebruiker vraagt de vertaling nu (F3.3.7 4d).</param>
/// <param name="WachtUren">De wachttijd voor de menselijke route (<see cref="Beslisregels.HumanSearchGraceHours"/>).</param>
internal sealed record BeslisInvoer(
    IReadOnlyList<Spoor> Sporen,
    MgOndertitels Mg,
    IReadOnlyCollection<string> ProviderIds,
    DateTimeOffset InBibliotheekSinds,
    bool ActieveSessie = false,
    bool GebruikerVraagt = false,
    int WachtUren = Beslisregels.HumanSearchGraceHours);

/// <summary>De uitkomst per item: een status uit het contract, de Nederlandse reden en, als de menselijke route nog wacht, tot wanneer.</summary>
/// <param name="Status">Een <c>nl_status</c> van <c>SubtitleItemStatus</c>.</param>
/// <param name="Reden">De reden in het Nederlands voor de UI.</param>
/// <param name="WachtTot">Alleen bij <c>wacht_op_mediaguard</c>.</param>
/// <param name="ZochtOp">Het <c>searched_at</c> van MediaGuard voor dit item, als dat bekend is.</param>
/// <param name="AanDeBeurt">Alle voorwaarden van F3.3.7 gelden; dit item mag vertaald worden zodra er vertaald wordt.</param>
internal sealed record Beslissing(string Status, string Reden, DateTimeOffset? WachtTot, DateTimeOffset? ZochtOp, bool AanDeBeurt)
{
    /// <summary>Gets a value indicating whether deze beslissing een vertaling start. In P4 nooit: <see cref="Beslisregels.TranslationEnabled"/> is uit.</summary>
    public bool StartVertaling => Beslisregels.TranslationEnabled && AanDeBeurt;
}

/// <summary>
/// De deterministische beslisregels "wanneer vertalen" (B03-043, BOUWPLAN F3.3.7), zonder IO en met een reden per uitkomst.
/// In P4 start geen enkele uitkomst een vertaling: de regel levert alleen status en reden.
/// </summary>
internal static class Beslisregels
{
    /// <summary>De wachttijd voor de menselijke route in uren (F5.7 <c>HumanSearchGraceHours</c>, standaard 72).</summary>
    public const int HumanSearchGraceHours = 72;

    /// <summary>Lokale modellen staan standaard uit (contract §1); in P4 start de beslisregel dus geen vertaling.</summary>
    public const bool TranslationEnabled = false;

    private const string Onbekend = "MediaGuard: onbekend. ";

    public static Beslissing Beslis(BeslisInvoer invoer, DateTimeOffset nu)
    {
        // Regel 2: een menselijke NL telt altijd, ook op gebruikersverzoek, en er wordt niets gedaan. Ook een verkeerd getagd spoor waarvan
        // de tekst (subtitle.inventory, B03-041) voor minstens 90 % Nederlands is.
        var menselijk = invoer.Sporen.Where(s => s.Herkomst is "ingebed" or "extern_media").ToList();
        if (menselijk.Any(s => s.Soort == "text" && (OndertitelInventaris.IsNl(s.Taal) || s.TaalUitTekst?.IsNl == true)))
        {
            return Klaar("menselijk_aanwezig", "Er is een Nederlandse ondertitel.");
        }

        if (invoer.Sporen.Any(s => s.Herkomst is "jelly_leon_machine" or "jelly_leon_sync" && OndertitelInventaris.IsNl(s.Taal)))
        {
            return Klaar("machine_gepubliceerd", "Er is alleen een Nederlandse ondertitel van Jelly Leon.");
        }

        // Regel 3: NL gewenst volgens MediaGuard; zonder uitspraak telt NL als gewenst (Jelly Leon heeft geen eigen instelling).
        var mg = invoer.Mg;
        var gekoppeld = mg.Status == MgStatus.Ok;
        var voorzet = gekoppeld ? string.Empty : Onbekend;
        if (gekoppeld && mg.NlGewenst == false)
        {
            return Klaar("niet_mogelijk", "MediaGuard wil geen Nederlandse ondertitel voor dit item.");
        }

        // Regel 4: heeft de menselijke route haar kans gehad?
        var grace = TimeSpan.FromHours(invoer.WachtUren);
        DateTimeOffset? zochtOp = invoer.ProviderIds.Select(id => id.ToUpperInvariant()).Where(mg.ZochtOp.ContainsKey).Select(id => mg.ZochtOp[id]).Cast<DateTimeOffset?>().Max();
        string? waarom = null;
        DateTimeOffset? wachtTot = null;
        if (invoer.GebruikerVraagt)
        {
            waarom = "een gebruiker vraagt om een vertaling";
        }
        else if (gekoppeld && mg.Bron is null)
        {
            waarom = "MediaGuard heeft geen ondertitelbron";
        }
        else
        {
            // Gekoppeld: vanaf het moment dat MediaGuard zocht; anders (of zonder bekend zoekmoment) vanaf het moment in de bibliotheek.
            wachtTot = (gekoppeld ? zochtOp : null) is { } z ? z + grace : invoer.InBibliotheekSinds + grace;
            if (nu >= wachtTot)
            {
                wachtTot = null;
                waarom = gekoppeld && zochtOp is not null ? "MediaGuard zocht al langer dan de wachttijd geleden" : "het item staat al langer dan de wachttijd in de bibliotheek";
            }
        }

        if (wachtTot is { } tot)
        {
            return new Beslissing("wacht_op_mediaguard", voorzet + string.Create(CultureInfo.InvariantCulture,
                $"Geen Nederlandse ondertitel; MediaGuard en de menselijke route krijgen tot {tot:yyyy-MM-dd HH:mm} (UTC) de tijd."), tot, zochtOp, false);
        }

        // Regel 5: een tekstbron.
        if (!menselijk.Any(s => s.Soort == "text"))
        {
            return Klaar("niet_mogelijk", voorzet + (menselijk.Count > 0 ? "Geen Nederlandse ondertitel; alleen beeldondertitels." : "Geen Nederlandse ondertitel en geen bron."));
        }

        // Regel 6: geen actieve sessie. Regel 7 (de planner) en de taalparen volgen bij de vertaalpijplijn; vertalen is in P4 uit.
        return invoer.ActieveSessie
            ? new Beslissing("in_wachtrij", voorzet + "Geen Nederlandse ondertitel; er wordt gekeken, dit item wacht tot het kijken klaar is.", null, zochtOp, false)
            : new Beslissing("in_wachtrij", voorzet + "Geen Nederlandse ondertitel; er is een tekstbron en de menselijke route had haar kans (" + waarom + ").", null, zochtOp, true);

        static Beslissing Klaar(string status, string reden) => new(status, reden, null, null, false);
    }
}
