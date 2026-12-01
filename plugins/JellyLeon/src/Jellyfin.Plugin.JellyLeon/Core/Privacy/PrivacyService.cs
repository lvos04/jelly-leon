using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Jellyfin.Data.Events.Users;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Core.Secrets;
using Jellyfin.Plugin.JellyLeon.Core.Storage;
using MediaBrowser.Controller.Events;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JellyLeon.Core.Privacy;

/// <summary>
/// Register van persoonsgegevens en de ene verwijderroute: na het verwijderen van een gebruiker staat zijn GUID in
/// geen enkele module-database meer — ook niet in die van een module die uit staat (plan §10.9).
/// </summary>
internal sealed class PrivacyService
{
    private readonly ModuleRegistry _modules;
    private readonly CoreDatabase _core;
    private readonly SecretStore _geheimen;

    public PrivacyService(ModuleRegistry modules, CoreDatabase core, SecretStore geheimen)
    {
        _modules = modules;
        _core = core;
        _geheimen = geheimen;
    }

    public IReadOnlyList<PersoonsgegevenRegel> Register()
    {
        var regels = new List<PersoonsgegevenRegel>
        {
            new("core", "idempotentie", "sessiepseudoniem", "herhaalde wijzigingen herkennen", "24 uur", "verzoeken van het account wissen, en bewaarde antwoorden waarin het account-ID staat"),
            new("core", "kinderprofielen", "accountpseudoniem en profielstatus", "kinderregels toepassen en de beheerkeuze bewaren", "tot het account wordt verwijderd", "profielrij wissen"),
            new("core", "outbox", "accountpseudoniem als actor van een gebeurtenis", "gebeurtenissen aan de Hub leveren", "30 dagen", "actor pseudonimiseren en de gebeurtenis behouden"),
            new("core", "hub_jti", "verzoekkenmerk zonder account-ID", "herhaling van Hub-verzoeken weigeren", "tot het token verloopt plus 30 seconden klokmarge", "herhaalbeveiliging behouden tot de termijn verstrijkt"),
        };
        regels.AddRange(_modules.Alle.SelectMany(m => m.Persoonsgegevens));
        return regels;
    }

    // Een bewaard antwoord (bijvoorbeeld E4 van Watch Together) kan het account-ID van een ander noemen (JLT-65).
    private const string NoemtAccount = "(instr(lower(body), $d) > 0 OR instr(lower(body), $n) > 0)";

    public string Pseudoniem(Guid gebruiker) => _geheimen.AccountPseudoniem(gebruiker);

    /// <summary>
    /// Wist de bewaarde antwoorden van de idempotentielaag van dit account (bij "vergeten"), zodat een herhaling met
    /// dezelfde sleutel geen gewiste gegevens teruggeeft (R-VEILIG-1).
    /// </summary>
    public int WisHerhalingen(Guid gebruiker) => _core.Db.Met(v =>
        JlDatabase.Voer(v, "DELETE FROM idempotentie WHERE instr(scope, $begin) = 1", ("$begin", "session:" + Pseudoniem(gebruiker) + "\n")));

    public int VerwijderGebruiker(Guid gebruiker)
    {
        var pseudoniem = Pseudoniem(gebruiker);
        var verwijderd = _core.Kinderprofielen.Met(v => JlDatabase.Voer(v, "DELETE FROM kinderprofielen WHERE account=$p", ("$p", pseudoniem)));
        verwijderd += _core.Db.Transactioneel(v =>
            JlDatabase.Voer(v, "DELETE FROM idempotentie WHERE instr(scope, $begin) = 1", ("$begin", "session:" + pseudoniem + "\n"))
            + JlDatabase.Voer(v, "DELETE FROM idempotentie WHERE " + NoemtAccount, ("$d", gebruiker.ToString("D")), ("$n", gebruiker.ToString("N")))
            + JlDatabase.Voer(v, "UPDATE outbox SET json=json_set(json, '$.actor.id', 'verwijderd') WHERE json_extract(json, '$.actor.id')=$p", ("$p", pseudoniem)));
        foreach (var module in _modules.Alle)
        {
            verwijderd += module.VerwijderGebruiker(gebruiker);
        }

        // Ook de resten weg: secure_delete overschrijft de vrije pagina's, dit kort het WAL in (JLT-65: 0 GUID's in de
        // bestanden, niet alleen in de tabellen).
        _core.Db.WisSporen();
        _core.Kinderprofielen.WisSporen();
        foreach (var module in _modules.Alle)
        {
            module.WisSporen();
        }

        return verwijderd;
    }

    public int TelGebruiker(Guid gebruiker)
    {
        var pseudoniem = Pseudoniem(gebruiker);
        return (int)_core.Kinderprofielen.Met(v => JlDatabase.Getal(v, "SELECT count(*) FROM kinderprofielen WHERE account=$p", ("$p", pseudoniem)))
            + (int)_core.Db.Met(v => JlDatabase.Getal(v, $$"""
                SELECT (SELECT count(*) FROM idempotentie WHERE instr(scope, $begin) = 1 OR {{NoemtAccount}})
                     + (SELECT count(*) FROM outbox WHERE json_extract(json, '$.actor.id')=$p)
                """, ("$begin", "session:" + pseudoniem + "\n"), ("$p", pseudoniem), ("$d", gebruiker.ToString("D")), ("$n", gebruiker.ToString("N"))))
            + _modules.Alle.Sum(m => m.TelGebruiker(gebruiker));
    }
}

/// <summary>De ene UserDeleted-afhandeling van de plugin (officiële gebeurtenis van de server).</summary>
internal sealed class UserDeletedConsumer : IEventConsumer<UserDeletedEventArgs>
{
    private readonly Func<PrivacyService>? _privacy;
    private readonly ILogger<UserDeletedConsumer> _log;

    /// <param name="privacy">Pas in <see cref="OnEvent"/> opgehaald: de server maakt alle afhandelaars buiten zijn
    /// foutafhandeling aan, dus een opslagfout bij het aanmaken zou zijn eigen gebruikersafhandeling raken (deel 1e).</param>
    /// <param name="log">Het log.</param>
    public UserDeletedConsumer(Func<PrivacyService>? privacy, ILogger<UserDeletedConsumer> log)
    {
        _privacy = privacy;
        _log = log;
    }

    public Task OnEvent(UserDeletedEventArgs eventArgs)
    {
        // Bij de serverstart geweigerde pluginopslag: geen dienst laden, geen geheim lezen of database openen.
        if (_privacy is null)
        {
            return Task.CompletedTask;
        }

        var rijen = _privacy().VerwijderGebruiker(eventArgs.Argument.Id);
        _log.LogInformation("Jelly Leon: gegevens van een verwijderd account gewist ({Rijen} rijen).", rijen);
        return Task.CompletedTask;
    }
}
