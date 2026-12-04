using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JellyLeon.Core.Modules;
using Jellyfin.Plugin.JellyLeon.Modules.WatchTogether;
using Jellyfin.Plugin.JellyLeon.Tests.Hulp;
using MediaBrowser.Controller.Session;
using MediaBrowser.Controller.SyncPlay;
using MediaBrowser.Controller.SyncPlay.PlaybackRequests;
using MediaBrowser.Controller.SyncPlay.Requests;
using MediaBrowser.Model.SyncPlay;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JellyLeon.Tests.Modules;

/// <summary>
/// B03-025 / JLT-03: haperbeleid route 1. De groep achter de decorator is <see cref="UpstreamGroep"/>, een model van de
/// upstream-toestandsmachine (WaitingGroupState, Group.HandleGroupWaitTimeout, SyncPlayManager.HandleRequest) met de
/// 30 s-groepswacht op de nepklok. De racetest draait gerandomiseerde reeksen met een vaste seed (JL_HAPER_SEED overschrijft).
/// </summary>
public sealed class WatchHaperTests : IDisposable
{
    /// <summary>De vaste seed van de racetest; staat ook in het bewijs (EVIDENCE JLT-03).</summary>
    public const int Seed = 20261203;

    private const int Reeksen = 250;
    private readonly Mock<ISessionManager> _sessies = new();
    private readonly Dictionary<Guid, User> _accounts = [];
    private readonly List<SessionInfo> _live = [];
    private readonly UpstreamGroep _upstream;
    private readonly Harnas _h;

    public WatchHaperTests()
    {
        _h = new Harnas(extraDiensten: services =>
        {
            services.AddSingleton(_sessies.Object);
            services.AddSingleton<ISyncPlayManager>(sp => new WatchDecorator(_upstream!, _sessies.Object, sp.GetRequiredService<IModuleSwitches>(),
                sp.GetRequiredService<WatchTogetherModule>, sp.GetRequiredService<WatchHuishouden>(), sp.GetRequiredService<TimeProvider>(),
                NullLogger<WatchDecorator>.Instance));
        });
        _upstream = new UpstreamGroep(_h.Klok);
        _sessies.SetupGet(s => s.Sessions).Returns(() => _live.ToArray());
        _h.Gebruikers.Setup(g => g.GetUserById(It.IsAny<Guid>())).Returns((Guid id) => _accounts.GetValueOrDefault(id));
        _h.Gebruikers.Setup(g => g.GetUsers()).Returns(() => _accounts.Values.ToList());
        _h.Schakelaars.Zet("watch", true);
    }

    public void Dispose() => _h.Dispose();

    private WatchDecorator Decorator => (WatchDecorator)_h.Dienst<ISyncPlayManager>();

    [Fact]
    public void NieuweGroepKrijgtHetServerbeleidStandaardWachten()
    {
        var (a, _, _) = Start(null);
        Assert.Equal(("wachten", 10), Beleid(a));
        _h.Schakelaars.Haperbeleid = ("doorgaan_na_wachttijd", 7);
        Decorator.LeaveGroup(a, new LeaveGroupRequest(), CancellationToken.None);
        _upstream.Reset(); // upstream geeft een nieuwe groep een nieuw ID
        Decorator.NewGroup(a, new NewGroupRequest("Tweede"), CancellationToken.None);
        Assert.Equal(("doorgaan_na_wachttijd", 7), Beleid(a));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(10)]
    [InlineData(25)]
    public void DoorgaanHervatBinnenWachttijdPlusTweeSeconden(int wachttijd)
    {
        var (a, b, c) = Start(("doorgaan_na_wachttijd", wachttijd));
        Client(b, Buffer());
        var begin = _h.Klok.Nu;
        while (_upstream.Staat == GroupStateType.Waiting && _h.Klok.Nu - begin < TimeSpan.FromSeconds(40))
        {
            Tik(1);
        }

        Assert.Equal(GroupStateType.Playing, _upstream.Staat);
        Assert.InRange((_h.Klok.Nu - begin).TotalSeconds, wachttijd, wachttijd + 2);
        var verzoek = Assert.Single(_upstream.Log, l => l.Module);
        Assert.Equal(PlaybackRequestType.Unpause, verzoek.Soort);
        Assert.Contains(verzoek.Sessie, new[] { a.Id, c.Id }); // namens een deelnemer die klaar is, nooit de haperaar
        // S-G4-11: de hervatting gaat als degraded-event (reden laggard, alleen de wachttijd in s) naar de Hub.
        var gemeld = Assert.Single(_h.Dienst<Jellyfin.Plugin.JellyLeon.Core.Outbox.Outbox>().Lees(0, 100).Events, e => (string?)e["event_type"] == "media.watchgroup.degraded");
        Assert.Equal("laggard", (string)gemeld["payload"]!["reason"]!);
    }

    [Fact]
    public void WachtenGedraagtZichAlsUpstream()
    {
        var (_, b, _) = Start(("wachten", 3));
        Client(b, Buffer());
        var begin = _h.Klok.Nu;
        while (_upstream.Staat == GroupStateType.Waiting)
        {
            Tik(1);
        }

        Assert.Equal(30, (_h.Klok.Nu - begin).TotalSeconds); // de upstream-groepswacht, niet de wachttijd
        Assert.DoesNotContain(_upstream.Log, l => l.Module);
    }

    [Fact]
    public void WachtenGeeftBijElkeReeksHetzelfdeVerloopAlsUpstreamZonderDecorator()
    {
        for (var i = 0; i < 40; i++)
        {
            var reeks = Seed + i;
            var metDecorator = Speel(reeks, ("wachten", 3), viaDecorator: true);
            var zonder = Speel(reeks, ("wachten", 3), viaDecorator: false);
            Assert.Equal(zonder, metDecorator);
        }
    }

    [Fact]
    public void DeelnemerVerlaatDeGroepTijdensDeWachttijd()
    {
        // (c) A was als enige klaar en vertrekt: geen fout en geen hervatting namens hem; de upstream-wacht blijft gelden.
        var (a, b, c) = Start(("doorgaan_na_wachttijd", 5));
        Client(c, Buffer());
        Client(b, Buffer());
        var begin = _h.Klok.Nu;
        Tik(2);
        Decorator.LeaveGroup(a, new LeaveGroupRequest(), CancellationToken.None);
        for (var i = 0; i < 10; i++)
        {
            Tik(1);
        }

        Assert.Equal(GroupStateType.Waiting, _upstream.Staat);
        Assert.DoesNotContain(_upstream.Log, l => l.Module);

        // Een vertrek maakt de bedoeling onzeker: ook nu C klaar is, doet de module niets en beslist de upstream-wacht.
        Client(c, Ready());
        while (_upstream.Staat == GroupStateType.Waiting)
        {
            Tik(1);
        }

        Assert.Equal(30, (_h.Klok.Nu - begin).TotalSeconds);
        Assert.Equal(GroupStateType.Playing, _upstream.Staat);
        Assert.DoesNotContain(_upstream.Log, l => l.Module);
    }

    [Fact]
    public void AndereDeelnemerVertrektVoorHetBufferen()
    {
        // Wie vóór het haperen vertrekt, telt niet mee; de module hervat namens C, nooit namens de vertrokken A.
        var (a, b, c) = Start(("doorgaan_na_wachttijd", 5));
        Decorator.LeaveGroup(a, new LeaveGroupRequest(), CancellationToken.None);
        Client(b, Buffer());
        for (var i = 0; i < 6; i++)
        {
            Tik(1);
        }

        Assert.Equal(GroupStateType.Playing, _upstream.Staat);
        Assert.Equal(c.Id, Assert.Single(_upstream.Log, l => l.Module).Sessie);
    }

    [Fact]
    public void PauzeTijdensDeWachttijdHoudtDeGroepStil()
    {
        var (a, b, _) = Start(("doorgaan_na_wachttijd", 3));
        Client(b, Buffer());
        Tik(1);
        Client(a, new PauseGroupRequest());
        for (var i = 0; i < 40; i++)
        {
            Tik(1);
        }

        Assert.Equal(GroupStateType.Paused, _upstream.Staat);
        Assert.DoesNotContain(_upstream.Log, l => l.Module);
    }

    [Fact]
    public void ModuleUitStuurtNiets()
    {
        var (_, b, _) = Start(("doorgaan_na_wachttijd", 3));
        Client(b, Buffer());
        _h.Schakelaars.Zet("watch", false);
        Tik(5);
        Assert.Equal(0, Decorator.HaperTik());
        Assert.DoesNotContain(_upstream.Log, l => l.Module);
    }

    [Fact]
    public void UnpauseVanuitPausedMaaktIedereenKlaar()
    {
        // Upstream gaat bij Unpause vanuit Paused direct naar Playing, zonder nieuwe Ready's; route 1 blijft daarna werken.
        var (a, b, _) = Start(("doorgaan_na_wachttijd", 3));
        Client(a, new PauseGroupRequest());
        Client(a, new UnpauseGroupRequest());
        Assert.Equal(GroupStateType.Playing, _upstream.Staat);
        Client(b, Buffer());
        Tik(4);
        Assert.Equal(GroupStateType.Playing, _upstream.Staat);
        Assert.Single(_upstream.Log, l => l.Module);
    }

    [Fact]
    public void DeelnemerBuitenDeDecoratorBlokkeertRoute1()
    {
        // Adversarial-review: A maakte de groep toen de module uit stond, B en C joinen via de decorator. Een Pause van A loopt
        // buiten het journaal; de module hervat dan nooit, ook niet als B of C klaar is.
        _h.Schakelaars.Haperbeleid = ("doorgaan_na_wachttijd", 3);
        _h.Schakelaars.Zet("watch", false);
        _live.Clear();
        _upstream.Reset();
        var (a, b, c) = (Sessie("A"), Sessie("B"), Sessie("C"));
        Decorator.NewGroup(a, new NewGroupRequest("Haperproef"), CancellationToken.None);
        _h.Schakelaars.Zet("watch", true);
        Decorator.JoinGroup(b, new JoinGroupRequest(_upstream.Id), CancellationToken.None);
        Decorator.JoinGroup(c, new JoinGroupRequest(_upstream.Id), CancellationToken.None);
        Client(a, new PlayGroupRequest([Guid.NewGuid()], 0, 0));
        foreach (var s in new[] { a, b, c })
        {
            Client(s, Ready());
        }

        _upstream.Log.Clear();
        Client(c, new SeekGroupRequest(10_000_000L));
        Client(a, new PauseGroupRequest());
        Client(c, Ready());
        Client(a, Ready());
        for (var i = 0; i < 40; i++)
        {
            Tik(1);
        }

        Assert.DoesNotContain(_upstream.Log, l => l.Module);
        Assert.Equal(0, _upstream.TegenPauze);
        Assert.Equal(GroupStateType.Paused, _upstream.Staat);

        // Ook zonder verzoek van A: zolang upstream een deelnemer kent die de decorator niet kent, doet de module niets.
        Client(c, new UnpauseGroupRequest());
        Client(b, Buffer());
        for (var i = 0; i < 10; i++)
        {
            Tik(1);
        }

        Assert.DoesNotContain(_upstream.Log, l => l.Module);
    }

    [Fact]
    public void PauzeTerwijlDeModuleKortUitStaatHoudtDeGroepStil()
    {
        // Module uit en weer aan binnen één tik: de Pause tijdens "uit" wist de afgeleide bedoeling.
        var (a, b, _) = Start(("doorgaan_na_wachttijd", 3));
        Client(b, Buffer());
        _h.Schakelaars.Zet("watch", false);
        Client(a, new PauseGroupRequest());
        _h.Schakelaars.Zet("watch", true);
        for (var i = 0; i < 40; i++)
        {
            Tik(1);
        }

        Assert.DoesNotContain(_upstream.Log, l => l.Module);
        Assert.Equal(GroupStateType.Paused, _upstream.Staat);
    }

    [Fact]
    public void VertrekTerwijlDeModuleUitStaatGeeftGeenHervatting()
    {
        // Review r2 bevinding A: C vertrekt terwijl de module uit staat, de module gaat binnen 30 s weer aan (vóór
        // ControleerSessies). Een Unpause van C mag dan niet op de oude groep worden gejournaliseerd.
        var (a, b, c) = Start(("doorgaan_na_wachttijd", 3));
        _h.Schakelaars.Zet("watch", false);
        Decorator.LeaveGroup(c, new LeaveGroupRequest(), CancellationToken.None);
        _h.Schakelaars.Zet("watch", true);
        Client(b, Buffer());
        Client(a, new PauseGroupRequest());
        Client(c, new UnpauseGroupRequest());
        Client(a, Ready());
        for (var i = 0; i < 40; i++)
        {
            Tik(1);
        }

        Assert.Equal(0, _upstream.TegenPauze);
        Assert.DoesNotContain(_upstream.Log, l => l.Module);
    }

    [Fact]
    public void WachttijdUitDeDatabaseWordtGeklemd()
    {
        // De nepschakelaars klemmen niet: in de database staat 1 s, de module gebruikt minstens 3 s.
        var (a, b, _) = Start(("doorgaan_na_wachttijd", 1));
        Assert.Equal(("doorgaan_na_wachttijd", 1), Beleid(a));
        Client(b, Buffer());
        Tik(2);
        Assert.DoesNotContain(_upstream.Log, l => l.Module);
        Tik(1);
        Assert.Single(_upstream.Log, l => l.Module);
    }

    /// <summary>
    /// JLT-03 racetest: minstens 200 gerandomiseerde reeksen met Pause, Seek, NextItem, Leave, Buffer, Ready en de upstream-30 s-
    /// timer tijdens de wachttijd (ook vlak vóór het Unpause-verzoek van de module). Eis: 0 keer hervatten tegen een waargenomen
    /// Pause in, 0 IgnoreWait-verzoeken van de module, elk moduleverzoek namens een deelnemer die klaar is.
    /// </summary>
    [Fact]
    public void Racetest()
    {
        var seed = int.TryParse(Environment.GetEnvironmentVariable("JL_HAPER_SEED"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : Seed;
        var hervat = 0;
        for (var i = 0; i < Reeksen; i++)
        {
            Speel(seed + i, ("doorgaan_na_wachttijd", 3 + ((seed + i) % 23)), viaDecorator: true);
            var module = _upstream.Log.Where(l => l.Module).ToList();
            Assert.True(_upstream.TegenPauze == 0, $"reeks {seed + i}: {_upstream.TegenPauze} hervatting(en) tegen een Pause in");
            Assert.All(module, l => Assert.Equal(PlaybackRequestType.Unpause, l.Soort));
            Assert.True(_upstream.NietKlaar == 0, $"reeks {seed + i}: moduleverzoek namens een deelnemer die niet klaar is");
            hervat += module.Count;
        }

        // Anders bewijst de reeks niets: route 1 moet ook echt hervatten.
        Assert.True(hervat >= Reeksen / 4, $"slechts {hervat} hervattingen in {Reeksen} reeksen (seed {seed})");
    }

    // Eén gerandomiseerde reeks; geeft het verloop (verzoeken van clients en de groepstoestand na elke stap) terug.
    private List<string> Speel(int reeks, (string, int) beleid, bool viaDecorator)
    {
        var rnd = new Random(reeks);
        var (a, b, c) = Start(beleid);
        var leden = new List<SessionInfo> { a, b, c };
        var spoor = new List<string>();
        ISyncPlayManager doel = viaDecorator ? Decorator : _upstream;
        for (var stap = 0; stap < 40 && leden.Count > 0; stap++)
        {
            var wie = leden[rnd.Next(leden.Count)];
            var keuze = rnd.Next(100);
            if (keuze < 25)
            {
                Client(wie, Buffer(), doel);
            }
            else if (keuze < 42)
            {
                Client(wie, Ready(), doel);
            }
            else if (keuze < 45)
            {
                Client(wie, Ready(verkeerdItem: true), doel);
            }
            else if (keuze < 55)
            {
                Client(wie, new PauseGroupRequest(), doel);
            }
            else if (keuze < 62)
            {
                Client(wie, new UnpauseGroupRequest(), doel);
            }
            else if (keuze < 68)
            {
                Client(wie, new SeekGroupRequest(rnd.Next(1, 1000) * 10_000_000L), doel);
            }
            else if (keuze < 72)
            {
                Client(wie, new NextItemGroupRequest(Guid.Empty), doel);
            }
            else if (keuze < 74 && leden.Count > 1)
            {
                doel.LeaveGroup(wie, new LeaveGroupRequest(), CancellationToken.None);
                leden.Remove(wie);
            }
            else if (keuze < 75)
            {
                Client(wie, new StopGroupRequest(), doel);
            }
            else
            {
                // Tijd tijdens (en rond) de wachttijd: de module en de upstream-timer in willekeurige volgorde.
                _h.Klok.Nu += TimeSpan.FromMilliseconds(rnd.Next(200, 12_000));
                _upstream.TimerVlakVoorModule = rnd.Next(2) == 0;
                if (rnd.Next(2) == 0)
                {
                    _upstream.TimerTik();
                }

                if (viaDecorator)
                {
                    Decorator.HaperTik();
                }

                _upstream.TimerTik();
            }

            spoor.Add(_upstream.Staat + "/" + _upstream.ResumePlaying);
        }

        foreach (var lid in leden)
        {
            doel.LeaveGroup(lid, new LeaveGroupRequest(), CancellationToken.None);
        }

        return spoor;
    }

    // Drie volwassen huishoudleden in één spelende groep; A maakte haar aan.
    private (SessionInfo A, SessionInfo B, SessionInfo C) Start((string, int)? beleid)
    {
        if (beleid is { } b)
        {
            _h.Schakelaars.Haperbeleid = b;
        }

        _live.Clear();
        _upstream.Reset();
        var (a, bb, c) = (Sessie("A"), Sessie("B"), Sessie("C"));
        Decorator.NewGroup(a, new NewGroupRequest("Haperproef"), CancellationToken.None);
        Decorator.JoinGroup(bb, new JoinGroupRequest(_upstream.Id), CancellationToken.None);
        Decorator.JoinGroup(c, new JoinGroupRequest(_upstream.Id), CancellationToken.None);
        Assert.Equal(3, _upstream.Leden.Count);
        Client(a, new PlayGroupRequest([Guid.NewGuid()], 0, 0));
        foreach (var s in new[] { a, bb, c })
        {
            Client(s, Ready());
        }

        Assert.Equal(GroupStateType.Playing, _upstream.Staat);
        _upstream.Log.Clear();
        _upstream.TegenPauze = _upstream.NietKlaar = _upstream.NaWeigering = 0;
        return (a, bb, c);
    }

    private (string, int) Beleid(SessionInfo s)
    {
        var meta = _h.Dienst<WatchTogetherModule>().LeesMeta(_upstream.Id, s.UserId);
        return (meta.Beleid, meta.Wachttijd);
    }

    private SessionInfo Sessie(string naam)
    {
        var account = new User(naam + Guid.NewGuid().ToString("N")[..6], "proef", "proef");
        _accounts[account.Id] = account;
        var sessie = new SessionInfo(_sessies.Object, NullLogger.Instance) { Id = Guid.NewGuid().ToString("N"), UserId = account.Id, UserName = account.Username };
        _live.Add(sessie);
        return sessie;
    }

    private void Client(SessionInfo s, IGroupPlaybackRequest verzoek, ISyncPlayManager? doel = null)
    {
        _upstream.Client = true;
        try
        {
            (doel ?? Decorator).HandleRequest(s, verzoek, CancellationToken.None);
        }
        finally
        {
            _upstream.Client = false;
        }
    }

    private void Tik(int seconden)
    {
        _h.Klok.Nu += TimeSpan.FromSeconds(seconden);
        Decorator.HaperTik();
        _upstream.TimerTik();
    }

    private static BufferGroupRequest Buffer() => new(DateTime.UnixEpoch, 0, false, Guid.Empty);

    private static ReadyGroupRequest Ready(bool verkeerdItem = false) => new(DateTime.UnixEpoch, 0, true, verkeerdItem ? Guid.NewGuid() : Guid.Empty);

    /// <summary>
    /// Model van één upstream-groep: dezelfde overgangen als WaitingGroupState (ResumePlaying), Paused-, Playing- en Idle-state
    /// voor deze verzoeken, de 30 s-groepswacht van Group.HandleGroupWaitTimeout en het laten vallen van een verzoek van een
    /// sessie buiten de groep (SyncPlayManager.HandleRequest). Telt hervattingen van de module tegen een Pause in.
    /// </summary>
    private sealed class UpstreamGroep(NepKlok klok) : ISyncPlayManager
    {
        private bool _pauzeSindsSpelen;
        private DateTimeOffset? _deadline;

        public Guid Id { get; private set; }

        public GroupStateType Staat { get; private set; }

        public bool ResumePlaying { get; private set; }

        public Dictionary<string, (SessionInfo Sessie, bool Buffert)> Leden { get; } = new(StringComparer.Ordinal);

        public List<(string Sessie, PlaybackRequestType Soort, bool Module)> Log { get; } = [];

        public bool Client { get; set; }

        public bool TimerVlakVoorModule { get; set; }

        public int TegenPauze { get; set; }

        public int NietKlaar { get; set; }

        public int NaWeigering { get; set; }

        public HashSet<string> Geweigerd { get; } = new(StringComparer.Ordinal);

        public void Reset()
        {
            Id = Guid.NewGuid();
            Staat = GroupStateType.Idle;
            ResumePlaying = _pauzeSindsSpelen = false;
            _deadline = null;
            Leden.Clear();
            Log.Clear();
            Geweigerd.Clear();
        }

        public GroupInfoDto NewGroup(SessionInfo session, NewGroupRequest request, CancellationToken cancellationToken)
        {
            Leden[session.Id] = (session, false);
            return Info();
        }

        public void JoinGroup(SessionInfo session, JoinGroupRequest request, CancellationToken cancellationToken) => Leden[session.Id] = (session, false);

        public void LeaveGroup(SessionInfo session, LeaveGroupRequest request, CancellationToken cancellationToken)
        {
            if (Leden.Remove(session.Id) && Staat == GroupStateType.Waiting)
            {
                Klaar(); // WaitingGroupState.SessionLeaving: zonder bufferaars verder als voorheen
            }
        }

        public List<GroupInfoDto> ListGroups(SessionInfo session, ListGroupsRequest request) => Leden.Count == 0 ? [] : [Info()];

        public GroupInfoDto GetGroup(SessionInfo session, Guid groupId) => groupId == Id && Leden.Count > 0 ? Info() : null!;

        public bool IsUserActive(Guid userId) => Leden.Values.Any(l => l.Sessie.UserId == userId);

        public void HandleRequest(SessionInfo session, IGroupPlaybackRequest request, CancellationToken cancellationToken)
        {
            var module = !Client;
            if (module && TimerVlakVoorModule)
            {
                TimerTik(); // de upstream-timer pakt het groepsslot net vóór het moduleverzoek
            }

            if (!Leden.TryGetValue(session.Id, out var lid))
            {
                return; // upstream laat het verzoek vallen
            }

            Log.Add((session.Id, request.Action, module));
            if (module)
            {
                if (Staat is GroupStateType.Paused or GroupStateType.Idle || (Staat == GroupStateType.Waiting && !ResumePlaying) || _pauzeSindsSpelen)
                {
                    TegenPauze++;
                }

                if (lid.Buffert && Geweigerd.Contains(session.Id))
                {
                    NaWeigering++; // de decorator ziet een geweigerde Ready niet; gevolg gelijk aan de upstream-wacht
                }
                else if (lid.Buffert)
                {
                    NietKlaar++;
                }
            }
            else if (request.Action is PlaybackRequestType.Pause or PlaybackRequestType.Stop)
            {
                _pauzeSindsSpelen = true;
            }
            else if (request.Action is PlaybackRequestType.Play or PlaybackRequestType.Unpause or PlaybackRequestType.NextItem)
            {
                _pauzeSindsSpelen = false;
            }

            var voor = Staat;
            switch (request.Action)
            {
                case PlaybackRequestType.Pause:
                    if (voor == GroupStateType.Playing)
                    {
                        Staat = GroupStateType.Paused;
                    }
                    else if (voor == GroupStateType.Waiting)
                    {
                        ResumePlaying = false;
                    }

                    break;
                case PlaybackRequestType.Stop:
                    Staat = GroupStateType.Idle;
                    ResumePlaying = false;
                    _deadline = null;
                    Iedereen(false);
                    break;
                case PlaybackRequestType.Unpause:
                    if (voor == GroupStateType.Waiting && ResumePlaying)
                    {
                        Speel(); // WaitingGroupState: Unpause dwingt spelen af, ook zonder Ready van iedereen
                    }
                    else if (voor == GroupStateType.Waiting)
                    {
                        ResumePlaying = true; // het gevaar uit UG-F1-3: na herstel speelt de groep juist
                    }
                    else if (voor == GroupStateType.Paused)
                    {
                        Speel(); // PausedGroupState: Unpause gaat direct naar Playing
                    }
                    else if (voor == GroupStateType.Idle)
                    {
                        Wacht(true);
                    }

                    break;
                case PlaybackRequestType.Play or PlaybackRequestType.NextItem:
                    Wacht(true);
                    break;
                case PlaybackRequestType.Seek:
                    Wacht(voor == GroupStateType.Playing || (voor == GroupStateType.Waiting && ResumePlaying));
                    break;
                case PlaybackRequestType.Buffer:
                    Geweigerd.Remove(session.Id);
                    if (voor is GroupStateType.Playing or GroupStateType.Paused)
                    {
                        Staat = GroupStateType.Waiting;
                        ResumePlaying = voor == GroupStateType.Playing;
                        _deadline = klok.Nu.AddSeconds(30);
                    }

                    if (voor != GroupStateType.Idle)
                    {
                        Leden[session.Id] = (lid.Sessie, true);
                    }

                    break;
                case PlaybackRequestType.Ready when Staat == GroupStateType.Waiting && ((ReadyGroupRequest)request).PlaylistItemId != Guid.Empty:
                    // WaitingGroupState: verkeerd playlist-item (of "lost in time"): de sessie blijft bufferen.
                    Leden[session.Id] = (lid.Sessie, true);
                    Geweigerd.Add(session.Id);
                    break;
                case PlaybackRequestType.Ready:
                    Leden[session.Id] = (lid.Sessie, false);
                    Geweigerd.Remove(session.Id);
                    if (Staat == GroupStateType.Waiting)
                    {
                        Klaar();
                    }

                    break;
            }
        }

        // Group.HandleGroupWaitTimeout: na 30 s met bufferaars verder (ResumePlaying) of pauzeren.
        public void TimerTik()
        {
            if (Staat != GroupStateType.Waiting || _deadline is not { } d || d > klok.Nu || !Leden.Values.Any(l => l.Buffert))
            {
                return;
            }

            _deadline = null;
            if (ResumePlaying)
            {
                Speel();
            }
            else
            {
                Iedereen(false);
                Staat = GroupStateType.Paused;
            }
        }

        private void Wacht(bool spelen)
        {
            Staat = GroupStateType.Waiting;
            ResumePlaying = spelen;
            Iedereen(true);
            _deadline = klok.Nu.AddSeconds(30);
        }

        private void Speel()
        {
            Iedereen(false);
            Staat = GroupStateType.Playing;
            _deadline = null;
        }

        private void Klaar()
        {
            if (Leden.Count > 0 && !Leden.Values.Any(l => l.Buffert))
            {
                Staat = ResumePlaying ? GroupStateType.Playing : GroupStateType.Paused;
                _deadline = null;
            }
        }

        private void Iedereen(bool buffert)
        {
            Geweigerd.Clear();
            foreach (var id in Leden.Keys.ToArray())
            {
                Leden[id] = (Leden[id].Sessie, buffert);
            }
        }

        private GroupInfoDto Info() => new(Id, "Haperproef", Staat, Leden.Values.Select(l => l.Sessie.UserName).ToList(), DateTime.UnixEpoch);
    }
}
