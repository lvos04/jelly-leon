using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Jellyfin.Plugin.JellyLeon.Core.Http;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace Jellyfin.Api.Controllers
{
    // Stand-ins met de volledige namen van de upstream-controllers (de plugin refereert Jellyfin.Api niet).
    public sealed class VideosController
    {
        public void GetVideoStream() { }

        public void GetVideoStreamByContainer() { }

        public void GetVideoStreamExtra() { }
    }

    public sealed class AudioController
    {
        public void GetAudioStream() { }

        public void GetAudioStreamByContainer() { }
    }

    public sealed class SubtitleController
    {
        public void GetSubtitle() { }

        public void GetSubtitleWithTicks() { }

        public void GetSubtitlePlaylist() { }
    }
}

namespace Jellyfin.Plugin.JellyLeon.Tests.Core
{
    using Jellyfin.Api.Controllers;

    /// <summary>
    /// B03-010 (S-G3-10, ADR-0042): het streaminlogfilter weigert alleen op de zes doelacties zonder geldige aanmelding,
    /// laat elke andere actie ongemoeid, staat zonder schakelaar of zonder clienttest in orde niet in de pijplijn, en de
    /// zelftest meldt alleen "geweigerd" als dat aantoonbaar zo is. De meting op een echte server staat in
    /// tools/jelly-leon/e2e/streaminlog_proef.py.
    /// </summary>
    public sealed class StreamInlogTests
    {
        private static readonly AuthorizationPolicy Beleid = new AuthorizationPolicyBuilder("CustomAuthentication").RequireAuthenticatedUser().Build();

        private static ControllerActionDescriptor Actie(Type controller, string methode) => new()
        {
            ControllerTypeInfo = controller.GetTypeInfo(),
            MethodInfo = controller.GetMethod(methode)!,
        };

        private static (StreamInlogFilter Filter, Mock<IPolicyEvaluator> Beoordelaar, StreamInlogStand Stand) Filter(PolicyAuthorizationResult uitkomst)
        {
            var provider = new Mock<IAuthorizationPolicyProvider>(MockBehavior.Strict);
            provider.Setup(p => p.GetDefaultPolicyAsync()).ReturnsAsync(Beleid);
            var beoordelaar = new Mock<IPolicyEvaluator>(MockBehavior.Strict);
            beoordelaar.Setup(b => b.AuthenticateAsync(Beleid, It.IsAny<HttpContext>())).ReturnsAsync(AuthenticateResult.NoResult());
            beoordelaar.Setup(b => b.AuthorizeAsync(Beleid, It.IsAny<AuthenticateResult>(), It.IsAny<HttpContext>(), It.IsAny<object?>())).ReturnsAsync(uitkomst);
            var stand = new StreamInlogStand(true, true);
            return (new StreamInlogFilter(provider.Object, beoordelaar.Object, stand, NullLogger<StreamInlogFilter>.Instance), beoordelaar, stand);
        }

        private static async Task<IActionResult?> Beoordeel(StreamInlogFilter filter, ActionDescriptor actie)
        {
            var context = new AuthorizationFilterContext(new ActionContext(new DefaultHttpContext(), new RouteData(), actie), new List<IFilterMetadata>());
            await filter.OnAuthorizationAsync(context);
            return context.Result;
        }

        public static TheoryData<Type, string> Doelacties() => new()
        {
            { typeof(VideosController), nameof(VideosController.GetVideoStream) },
            { typeof(VideosController), nameof(VideosController.GetVideoStreamByContainer) },
            { typeof(AudioController), nameof(AudioController.GetAudioStream) },
            { typeof(AudioController), nameof(AudioController.GetAudioStreamByContainer) },
            { typeof(SubtitleController), nameof(SubtitleController.GetSubtitle) },
            { typeof(SubtitleController), nameof(SubtitleController.GetSubtitleWithTicks) },
        };

        [Fact]
        public void Precies_de_zes_acties_uit_ADR_0042_en_niets_meer()
        {
            var verwacht = Doelacties().Select(r => ((Type)r.Data.Item1).FullName + "." + r.Data.Item2).ToHashSet();
            Assert.Equal(verwacht, StreamInlog.Doelacties.Keys.ToHashSet());
            Assert.Equal(4, StreamInlog.Doelacties.Values.Count(g => g == "stream"));
            Assert.Equal(2, StreamInlog.Doelacties.Values.Count(g => g == "ondertitel"));
        }

        [Theory]
        [MemberData(nameof(Doelacties))]
        public async Task Doelactie_zonder_aanmelding_geeft_een_uitdaging_met_de_schemas_van_de_server(Type controller, string methode)
        {
            var (filter, _, _) = Filter(PolicyAuthorizationResult.Challenge());

            var uitdaging = Assert.IsType<ChallengeResult>(await Beoordeel(filter, Actie(controller, methode)));

            Assert.Equal(["CustomAuthentication"], uitdaging.AuthenticationSchemes);
        }

        [Fact]
        public async Task Doelactie_aangemeld_maar_geweigerd_geeft_403()
        {
            var (filter, _, _) = Filter(PolicyAuthorizationResult.Forbid());

            Assert.IsType<ForbidResult>(await Beoordeel(filter, Actie(typeof(AudioController), nameof(AudioController.GetAudioStream))));
        }

        [Fact]
        public async Task Doelactie_met_geldige_aanmelding_loopt_ongewijzigd_door()
        {
            var (filter, beoordelaar, _) = Filter(PolicyAuthorizationResult.Success());

            Assert.Null(await Beoordeel(filter, Actie(typeof(SubtitleController), nameof(SubtitleController.GetSubtitle))));
            beoordelaar.Verify(b => b.AuthorizeAsync(Beleid, It.IsAny<AuthenticateResult>(), It.IsAny<HttpContext>(), It.IsAny<object?>()), Times.Once);
        }

        [Theory]
        [InlineData(typeof(VideosController), nameof(VideosController.GetVideoStreamExtra))]
        [InlineData(typeof(SubtitleController), nameof(SubtitleController.GetSubtitlePlaylist))]
        [InlineData(typeof(EigenController), nameof(EigenController.GetVideoStream))]
        public async Task Andere_actie_ook_met_dezelfde_methodenaam_wordt_niet_beoordeeld(Type controller, string methode)
        {
            var (filter, beoordelaar, stand) = Filter(PolicyAuthorizationResult.Challenge());

            Assert.Null(await Beoordeel(filter, Actie(controller, methode)));
            beoordelaar.VerifyNoOtherCalls();
            Assert.True(stand.Waargenomen);
        }

        [Fact]
        public async Task Geen_controlleractie_wordt_niet_beoordeeld()
        {
            var (filter, beoordelaar, _) = Filter(PolicyAuthorizationResult.Challenge());

            Assert.Null(await Beoordeel(filter, new ActionDescriptor()));
            beoordelaar.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Een_fout_in_de_beoordeling_laat_de_actie_niet_lopen()
        {
            var provider = new Mock<IAuthorizationPolicyProvider>();
            provider.Setup(p => p.GetDefaultPolicyAsync()).ThrowsAsync(new InvalidOperationException("kapot"));
            var filter = new StreamInlogFilter(provider.Object, Mock.Of<IPolicyEvaluator>(), new StreamInlogStand(true, true), NullLogger<StreamInlogFilter>.Instance);

            await Assert.ThrowsAsync<InvalidOperationException>(() => Beoordeel(filter, Actie(typeof(VideosController), nameof(VideosController.GetVideoStream))));
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData("", false)]
        [InlineData("0", false)]
        [InlineData("true", false)]
        [InlineData(" 1", false)]
        [InlineData("1", true)]
        public void Registratie_zet_het_filter_na_de_clienttest_alleen_met_precies_1_in_de_pijplijn(string? waarde, bool verwacht)
        {
            using var sp = Registreer(waarde, clienttestInOrde: true);
            var filters = sp.GetRequiredService<IOptions<MvcOptions>>().Value.Filters;
            var stand = sp.GetRequiredService<StreamInlogStand>();

            Assert.Equal(verwacht, filters.OfType<TypeFilterAttribute>().Any(f => f.ImplementationType == typeof(StreamInlogFilter)));
            Assert.Equal(verwacht ? 1 : 0, filters.Count);
            Assert.Equal(verwacht, stand.Aangevraagd);
            Assert.Equal(verwacht, stand.Actief);
        }

        [Fact]
        public void Registratie_zonder_clienttest_in_orde_zet_geen_filter_ook_niet_met_de_schakelaar_aan()
        {
            using var sp = Registreer("1", clienttestInOrde: false);
            var filters = sp.GetRequiredService<IOptions<MvcOptions>>().Value.Filters;
            var stand = sp.GetRequiredService<StreamInlogStand>();

            Assert.Empty(filters);
            Assert.True(stand.Aangevraagd);
            Assert.False(stand.Actief);
        }

        [Fact]
        public void Registratie_volgt_standaard_de_vastgelegde_clienttest_die_nu_niet_in_orde_is()
        {
            var diensten = new ServiceCollection();
            diensten.AddOptions();
            StreamInlogRegistratie.Registreer(diensten, n => n == StreamInlog.Schakelaar ? "1" : null);
            using var sp = diensten.BuildServiceProvider();

            // S-G3-10: de Android TV-app breekt met het filter aan, dus de schakelaar blijft zonder werking (B03-010).
            Assert.False(StreamInlog.ClienttestInOrde);
            Assert.StartsWith("wijziging uit: ", StreamInlog.ClienttestUitkomst, StringComparison.Ordinal);
            Assert.Empty(sp.GetRequiredService<IOptions<MvcOptions>>().Value.Filters);
            Assert.False(sp.GetRequiredService<StreamInlogStand>().Actief);
        }

        private static ServiceProvider Registreer(string? waarde, bool clienttestInOrde)
        {
            var diensten = new ServiceCollection();
            diensten.AddOptions();
            StreamInlogRegistratie.Registreer(diensten, n => n == StreamInlog.Schakelaar ? waarde : null, clienttestInOrde);
            return diensten.BuildServiceProvider();
        }

        private static StreamInlogZelftest Zelftest(StreamInlogStand stand, params ActionDescriptor[] acties)
        {
            var provider = new Mock<IActionDescriptorCollectionProvider>();
            provider.Setup(p => p.ActionDescriptors).Returns(new ActionDescriptorCollection(acties, 1));
            return new StreamInlogZelftest(stand, provider.Object);
        }

        private static ActionDescriptor[] AlleDoelacties() =>
            Doelacties().Select(r => (ActionDescriptor)Actie((Type)r.Data.Item1, r.Data.Item2)).ToArray();

        [Fact]
        public void Zelftest_schakelaar_uit_meldt_niet_geweigerd()
        {
            var uitslag = Zelftest(new StreamInlogStand(false, false), AlleDoelacties()).Meet();

            Assert.Equal(("niet_geweigerd", "niet_geweigerd", "niet_geweigerd"), (uitslag.StreamRoutes, uitslag.OndertitelRoutes, uitslag.AfbeeldingRoutes));
            Assert.False(uitslag.AnoniemGeweigerd);
            Assert.False(uitslag.Aangevraagd);
            Assert.Empty(uitslag.OntbrekendeActies);
            Assert.Equal(StreamInlog.ClienttestUitkomst, uitslag.Clienttest);
        }

        [Fact]
        public void Zelftest_actief_maar_nog_niet_in_de_pijplijn_gezien_meldt_onbekend()
        {
            var uitslag = Zelftest(new StreamInlogStand(true, true), AlleDoelacties()).Meet();

            Assert.Equal(("onbekend", "onbekend"), (uitslag.StreamRoutes, uitslag.OndertitelRoutes));
        }

        [Fact]
        public void Zelftest_actief_en_gezien_meldt_geweigerd_maar_afbeeldingen_blijven_open()
        {
            var stand = new StreamInlogStand(true, true);
            stand.Neem();

            var uitslag = Zelftest(stand, AlleDoelacties()).Meet();

            Assert.Equal(("geweigerd", "geweigerd", "niet_geweigerd"), (uitslag.StreamRoutes, uitslag.OndertitelRoutes, uitslag.AfbeeldingRoutes));
            Assert.False(uitslag.AnoniemGeweigerd); // afbeeldingen vallen buiten B03-010 (ADR-0042)
        }

        [Fact]
        public void Zelftest_een_ontbrekende_doelactie_maakt_alleen_die_groep_onbekend()
        {
            var stand = new StreamInlogStand(true, true);
            stand.Neem();
            var acties = AlleDoelacties().Where(a => ((ControllerActionDescriptor)a).MethodInfo.Name != nameof(SubtitleController.GetSubtitleWithTicks)).ToArray();

            var uitslag = Zelftest(stand, acties).Meet();

            Assert.Equal(("geweigerd", "onbekend"), (uitslag.StreamRoutes, uitslag.OndertitelRoutes));
            Assert.Equal(["Jellyfin.Api.Controllers.SubtitleController.GetSubtitleWithTicks"], uitslag.OntbrekendeActies);
        }

        /// <summary>Een eigen controller met dezelfde methodenaam als een doelactie (andere volledige naam).</summary>
        public sealed class EigenController
        {
            public void GetVideoStream() { }
        }
    }
}
