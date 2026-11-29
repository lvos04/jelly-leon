using System;
using System.Collections.Generic;
using System.Linq;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Configuration;
using Jellyfin.Plugin.JellyLeon.Core.Privacy;
using Jellyfin.Plugin.JellyLeon.Modules.Recommendations.Engine;
using MediaBrowser.Controller.Library;

namespace Jellyfin.Plugin.JellyLeon.Modules.Recommendations;

/// <summary>
/// Profielen en huishoudprivacy van F2 (B03-034, BG-16 optie 1). Kind is uitsluitend de gemeenschappelijke
/// <see cref="KidPolicy.IsKid"/>. Huishoudsignalen: server standaard uit, per gebruiker opt-in in twee richtingen,
/// k-anonimiteit zonder de vrager, kinderen in beide richtingen uitgesloten en alleen een nachtelijke momentopname.
/// </summary>
internal sealed class AanbevelingsProfielen(RecommendationsModule module, KidPolicy kind, IUserManager gebruikers,
    Func<HouseholdOptions> huishouden, TimeProvider klok)
{
    internal const string Huishouden = "server";

    private static readonly string[] _kindvelden =
        [ProfielKeuzes.Delen, ProfielKeuzes.Gebruiken, ProfielKeuzes.Evaluatie, ProfielKeuzes.Exploratie];

    public bool IsKind(User gebruiker) => kind.IsKid(gebruiker);

    /// <summary>De keuzes zoals ze gelden: voor een kind vast uit (evaluatie vast afgemeld) en vergrendeld.</summary>
    public ProfielKeuzes Effectief(User gebruiker) => Effectief(module.LeesKeuzes(gebruiker.Id), IsKind(gebruiker));

    internal static ProfielKeuzes Effectief(ProfielKeuzes opgeslagen, bool isKind) => isKind
        ? new(false, false, true, _kindvelden)
        : opgeslagen with
        {
            // Een vergrendeld huishoudveld staat altijd uit, ook als er nog een oude opt-in bewaard is.
            DeeltMijn = opgeslagen.DeeltMijn && !opgeslagen.Velden.Contains(ProfielKeuzes.Delen),
            GebruiktAnderen = opgeslagen.GebruiktAnderen && !opgeslagen.Velden.Contains(ProfielKeuzes.Gebruiken),
        };

    public bool HuishoudenAan => huishouden().Enabled;

    /// <summary>Telt deze gebruiker nu mee als deler (server aan, volwassen, eigen opt-in, niet vergrendeld)?</summary>
    public bool IsDeler(User gebruiker) => HuishoudenAan && !IsKind(gebruiker) && Effectief(gebruiker).DeeltMijn;

    /// <summary>De huidige delers voor de nachtelijke momentopname.</summary>
    /// <summary>Alle profielen, alleen om te tellen (herberekening).</summary>
    public IReadOnlyList<User> Alle() => gebruikers.GetUsers().ToArray();

    public IReadOnlyList<User> Delers() => HuishoudenAan ? gebruikers.GetUsers().Where(IsDeler).ToArray() : [];

    /// <summary>Alleen tussen 03:00 en 05:00 lokale tijd en hooguit eens per nacht (geen live herberekening).</summary>
    public bool NachtAanDeBeurt(DateTimeOffset nu)
    {
        var uur = TimeZoneInfo.ConvertTime(nu, klok.LocalTimeZone).Hour;
        return uur is >= 3 and < 5 && (module.HuishoudenBerekend() is not { } vorige || nu - vorige > TimeSpan.FromHours(20));
    }

    /// <summary>
    /// Vult het kijkprofiel met de privacyregels. Een deler die intussen kind is geworden, zijn opt-in introk of
    /// vergrendeld werd, valt meteen weg; nieuwe opt-ins tellen pas na de volgende nacht.
    /// </summary>
    public Kijkprofiel Verrijk(User vrager, Kijkprofiel basis)
    {
        var isKind = IsKind(vrager);
        var opties = huishouden();
        if (isKind || !opties.Enabled)
        {
            return basis with { Volwassen = !isKind, HuishoudenAan = false, Delers = [] };
        }

        var mijn = Id(vrager.Id);
        var delers = module.LeesHuishouden()
            .Where(d => d.Key != mijn && Guid.TryParseExact(d.Key, "N", out var id) && gebruikers.GetUserById(id) is { } deler && IsDeler(deler))
            .Select(d => new Deler(d.Key, Huishouden, true, true, d.Value)).ToArray();
        return basis with
        {
            Volwassen = true,
            HuishoudenAan = true,
            Huishouden = Huishouden,
            Ontvangt = Effectief(vrager).GebruiktAnderen,
            MinimumDelers = Math.Clamp(opties.MinimumSharers, 3, 10),
            Delers = delers,
        };
    }

    /// <summary>
    /// Past de eigen feedback en onboarding toe (B03-035). Alleen rijen van de vrager zelf; een item buiten zijn toegang
    /// valt vanzelf weg, omdat de engine alleen zichtbare titels kent.
    /// </summary>
    public Kijkprofiel Eigen(User vrager, Kijkprofiel basis, IReadOnlyList<Titel> titels)
    {
        var perId = titels.ToDictionary(t => t.Id, StringComparer.Ordinal);
        var niet = new HashSet<string>(basis.NietInteressant, StringComparer.Ordinal);
        var nietTermen = new HashSet<string>(StringComparer.Ordinal);
        var minder = new HashSet<string>(StringComparer.Ordinal);
        var meer = new HashSet<string>(StringComparer.Ordinal);
        var toestand = basis.Toestand.ToDictionary(t => t.Item, StringComparer.Ordinal);
        foreach (var f in module.EigenFeedback(vrager.Id, zonderWezen: true))
        {
            var item = Id(f.Item);
            if (!perId.TryGetValue(item, out var titel))
            {
                continue;
            }

            IEnumerable<string> termen = f.Bereik switch
            {
                "genre" => ["genre/" + Kenmerken.Genre(f.Genre)],
                "collection" => titel.Collecties.Select(c => "collectie/" + c.Trim().ToLowerInvariant()),
                _ => [],
            };
            switch (f.Soort, f.Bereik)
            {
                case ("not_interested", "collection"):
                    niet.UnionWith(titel.Collecties);
                    break;
                case ("not_interested", "genre"):
                    nietTermen.UnionWith(termen);
                    break;
                case ("not_interested", _):
                    niet.Add(item);
                    break;
                case ("less_like_this", "genre" or "collection"):
                    minder.UnionWith(termen);
                    break;
                case ("more_like_this", "genre" or "collection"):
                    meer.UnionWith(termen);
                    break;
                case ("less_like_this" or "more_like_this", _):
                    var oud = toestand.GetValueOrDefault(item) ?? new Kijktoestand(item, null);
                    toestand[item] = f.Soort == "less_like_this" ? oud with { Minder = true } : oud with { Meer = true };
                    break;
            }
        }

        var (genres, gekozen, _) = module.LeesOnboarding(vrager.Id);
        return basis with
        {
            Toestand = [.. toestand.Values.OrderBy(t => t.Item, StringComparer.Ordinal)],
            NietInteressant = niet,
            NietTermen = nietTermen,
            MinderTermen = minder,
            MeerTermen = meer,
            OnboardingGenres = genres,
            OnboardingTitels = gekozen.Where(perId.ContainsKey).ToHashSet(StringComparer.Ordinal),
        };
    }

    private static string Id(Guid id) => id.ToString("N");
}
