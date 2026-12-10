using System;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Privacy;
using MediaBrowser.Controller.Authentication;
using MediaBrowser.Controller.Net;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.JellyLeon.Core.Http;

/// <summary>Uitkomst van de sessiecontrole van de server.</summary>
internal sealed record SessieIdentiteit(Guid? GebruikerId, bool IsBeheerder, bool IsKid, bool MagSyncPlay = false, string? Gebruikersnaam = null, string? ApparaatId = null,
    bool IsOndertitelBeheerder = false)
{
    /// <summary>Gets a value indicating whether deze sessie ondertitels mag aanvragen, corrigeren en beoordelen (beheerder of <c>EnableSubtitleManagement</c>).</summary>
    public bool MagOndertitelBeheer => GebruikerId is not null && !IsKid && (IsBeheerder || IsOndertitelBeheerder);

    public void EisToegang(JlAuth auth)
    {
        if (auth is JlAuth.OndertitelGebruiker or JlAuth.OndertitelBeheer)
        {
            if (GebruikerId is null || GebruikerId == Guid.Empty)
            {
                throw Fouten.Verboden("user_required");
            }

            // B03 F3.5.1 en S-P5-106 Bouw 4: een kinderprofiel ziet deze module niet (404, geen 403 die het bestaan verraadt).
            if (IsKid)
            {
                throw Fouten.NietGevonden();
            }

            if (auth == JlAuth.OndertitelBeheer && !MagOndertitelBeheer)
            {
                throw Fouten.Verboden("subtitle_management_required");
            }

            return;
        }

        if (auth == JlAuth.GebruikersSessie)
        {
            if (GebruikerId is null || GebruikerId == Guid.Empty)
            {
                throw Fouten.Verboden("user_required");
            }

            return;
        }

        if (IsKid)
        {
            throw Fouten.Verboden("kid_profile");
        }

        if (!IsBeheerder || (auth == JlAuth.PersoonlijkeBeheerder && GebruikerId is null))
        {
            throw Fouten.Verboden("admin_required");
        }
    }
}

/// <summary>Controleert een gewone serversessie (of API-sleutel) via de officiële auth-service van de server.</summary>
internal interface ISessionAuthenticator
{
    Task<SessieIdentiteit> AuthenticeerAsync(HttpRequest verzoek);
}

/// <summary>Sessiecontrole via <see cref="IAuthService"/>; de plugin leest zelf geen tokens of wachtwoorden.</summary>
internal sealed class JellyfinSessionAuthenticator : ISessionAuthenticator
{
    private readonly IAuthService _auth;
    private readonly KidPolicy? _kindbeleid;

    public JellyfinSessionAuthenticator(IAuthService auth, KidPolicy? kindbeleid)
    {
        _auth = auth;
        _kindbeleid = kindbeleid;
    }

    public async Task<SessieIdentiteit> AuthenticeerAsync(HttpRequest verzoek)
    {
        AuthorizationInfo info;
        try
        {
            info = await _auth.Authenticate(verzoek).ConfigureAwait(false);
        }
        catch (Exception fout) when (fout is AuthenticationException or MediaBrowser.Controller.Net.SecurityException or System.Security.SecurityException)
        {
            throw Fouten.NietGeauthenticeerd("invalid_token");
        }

        if (info.IsApiKey)
        {
            return new SessieIdentiteit(null, true, false);
        }

        if (!info.IsAuthenticated || info.User is null)
        {
            throw Fouten.NietGeauthenticeerd("invalid_token");
        }

        // Bij geweigerde opslag volgt altijd een fout in het routefilter. Lees daar geen profielopslag.
        var kind = _kindbeleid?.IsKid(info.User) ?? KidPolicy.Signalen(info.User).SteltKindVoor;
        return new SessieIdentiteit(info.User.Id, info.User.HasPermission(PermissionKind.IsAdministrator), kind,
            info.User.SyncPlayAccess is SyncPlayUserAccessType.CreateAndJoinGroups or SyncPlayUserAccessType.JoinGroups, info.User.Username,
            string.IsNullOrEmpty(info.DeviceId) ? null : info.DeviceId, info.User.HasPermission(PermissionKind.EnableSubtitleManagement));
    }
}
