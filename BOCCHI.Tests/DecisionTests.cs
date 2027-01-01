using System.Numerics;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Mobs;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services.Logging;
using BOCCHI.Common.Services.Paths;
using BOCCHI.Treasure.Hunt;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Config;
using Ocelot.Chain;
using Ocelot.Chain.Middleware.Step;
using Ocelot.Services.Pathfinding;
using Xunit;

namespace BOCCHI.Tests;

public class DecisionTests
{
    [Theory]
    [InlineData(AutoRepairMethod.MenderNpc, false, true)]
    [InlineData(AutoRepairMethod.PreferMender, false, false)]
    [InlineData(AutoRepairMethod.PreferMender, true, true)]
    [InlineData(AutoRepairMethod.SelfRepair, true, false)]
    public void OnlyTheMenderSettingWalksToAFarMender(AutoRepairMethod method, bool nearby, bool expected)
    {
        Assert.Equal(expected, BOCCHI.Services.Repair.RepairService.ShouldUseMender(method, nearby));
    }

    [Fact]
    public void ZoneMender_PicksNearestInThisZone()
    {
        (uint, string, uint, Vector3)[] menders =
        [
            (1, "far", 1252, new Vector3(100, 0, 0)),
            (2, "other zone", 129, new Vector3(1, 0, 0)),
            (3, "near", 1252, new Vector3(10, 0, 0)),
        ];

        Assert.True(BOCCHI.Services.Repair.RepairNpc.TryPickZoneMender(menders, 1252, Vector3.Zero, out uint id, out Vector3 at));
        Assert.Equal(3u, id);
        Assert.Equal(new Vector3(10, 0, 0), at);
        Assert.False(BOCCHI.Services.Repair.RepairNpc.TryPickZoneMender(menders, 1, Vector3.Zero, out _, out _));
    }

    [Fact]
    public void TheSpotTheHuntSwitchedToStaysFirstWhateverTheRebuildFilters()
    {
        Assert.Equal([1790u], LiveDivert.RouteStart([1820u, 1790u], 1790u, id => id == 1804u));
        Assert.Equal([9u, 5u, 7u], LiveDivert.RouteStart([5u, 7u, 9u], 9u));
        Assert.Equal([7u], LiveDivert.RouteStart([5u, 7u], null, id => id == 7u));
    }

    private static MappingTheRealmTrip Trip(IChainManager manager, IMappingTheRealmIpc? mtr = null, Func<bool>? busy = null)
    {
        IChain chain = StandIn.For<IChain>(c => c
            .Answers("UseMiddleware", _ => c)
            .Answers("UseStepMiddleware", _ => c)
            .Answers("Then", _ => c));
        IZone zone = StandIn.For<IZone>(z => z.Answers("get_TerritoryType", (ushort)1252));
        return new(
            "Test",
            MappingTheRealmTrips.PartialWithin,
            StandIn.For<IChainFactory>(f => f.Answers("Create", _ => chain)),
            manager,
            mtr ?? StandIn.For<IMappingTheRealmIpc>(),
            StandIn.For<IZoneProvider>(z => z.Answers("GetZone", zone)),
            StandIn.For<Dalamud.Plugin.Services.ICondition>(c => c.Answers("Any", _ => busy?.Invoke() == true)),
            new QuietLog<MappingTheRealmTrips>());
    }

    [Fact]
    public void ACofferDroppingInAndOutOfViewKeepsTheSameTrip()
    {
        IChainManager manager = StandIn.For<IChainManager>(m => m.Answers("Manage", _ => new TaskCompletionSource<ChainResult>().Task));
        MappingTheRealmTrip leg = Trip(manager);
        Vector3 coffer = new(100f, 0f, 100f);
        int Trips() => ((StandIn)(object)manager).Calls.Count(c => c == "Manage");

        leg.Go(coffer, 2f, baseId: 2014741);
        leg.Go(coffer, 25f);
        leg.Go(coffer, 2f, baseId: 2014741);
        Assert.Equal(1, Trips());
        Assert.True(leg.HeadsForObject);

        leg.Go(coffer + new Vector3(10f, 0f, 0f), 25f);
        Assert.Equal(2, Trips());
    }

    [Fact]
    public void AFailedObjectTripEndingBesideItCounts()
    {
        IChainManager manager = StandIn.For<IChainManager>(m => m.Answers("Manage", _ => Task.FromResult(ChainResult.Failure("untargetable"))));
        MappingTheRealmTrip leg = Trip(manager);
        Vector3 carrot = new(100f, 50f, 100f);

        leg.Go(carrot, 2f, baseId: 2010139);
        Assert.True(leg.Reached(carrot + new Vector3(0.1f, 0f, 0f), carrot, 2f));
        Assert.False(leg.Reached(carrot + new Vector3(6f, 0f, 0f), carrot, 2f));
        Assert.False(leg.Reached(carrot + new Vector3(0f, 20f, 0f), carrot, 2f));
    }

    [Fact]
    public void AnObjectTripStoppedFromOutsideIsAskedForAgainAsAnObjectTrip()
    {
        int trips = 0;
        IChainManager manager = StandIn.For<IChainManager>(m => m.Answers("Manage", _ =>
            trips++ == 0 ? Task.FromResult(ChainResult.Canceled()) : new TaskCompletionSource<ChainResult>().Task));
        MappingTheRealmTrip leg = Trip(manager);
        Vector3 coffer = new(100f, 0f, 100f);

        leg.Go(coffer, 2f, baseId: 1849);
        Assert.False(leg.Failed);
        leg.Go(coffer, 2f, baseId: 1849);
        Assert.True(leg.HeadsForObject);
        Assert.Equal(2, trips);
    }

    [Fact]
    public void AFailedObjectTripIsAskedForAgainAsAnObjectTrip()
    {
        int trips = 0;
        IChainManager manager = StandIn.For<IChainManager>(m => m.Answers("Manage", _ =>
            trips++ == 0 ? Task.FromResult(ChainResult.Failure("stopped")) : new TaskCompletionSource<ChainResult>().Task));
        MappingTheRealmTrip leg = Trip(manager);
        Vector3 coffer = new(100f, 0f, 100f);

        leg.Go(coffer, 2f, baseId: 1849);
        leg.Cancel();
        leg.Go(coffer, 2f, baseId: 1849);
        Assert.True(leg.HeadsForObject);
    }

    [Fact]
    public void ASharedSpotOnlyMovesTheBuiltInSpotItIsClosestTo()
    {
        List<Vector3> Correct(List<Vector3> baked, List<Vector3> remote) =>
            BOCCHI.Treasure.Services.CrowdsourcedPadCorrection.CorrectBaked(baked, remote, 9f, p => p, (_, p) => p);
        Vector3 origin = new(0f, 100f, 0f);

        Assert.Equal([origin with { X = 10f }], Correct([origin], [origin with { X = 10f }]));
        Assert.Equal([origin], Correct([origin], [origin with { X = 2f }]));
        Assert.Equal([origin], Correct([origin], [origin with { X = 60f }]));
        Assert.Equal([origin, origin with { X = 12f }], Correct([origin, origin with { X = 12f }], [origin with { X = 10f }]));
    }

    [Fact]
    public void ASpotYouCanSeeOnlyWinsWhenItIsClearlyCloser()
    {
        Assert.True(LiveDivert.IsWorthIt(currentIsLive: false, liveDistance: 200f, currentDistance: 100f));
        Assert.False(LiveDivert.IsWorthIt(currentIsLive: true, liveDistance: 96f, currentDistance: 100f));
        Assert.True(LiveDivert.IsWorthIt(currentIsLive: true, liveDistance: 90f, currentDistance: 100f));
    }

    [Fact]
    public void TheHuntDoesNotSwitchBackToASpotItLeftUntilThatSpotIsDone()
    {
        Assert.True(LiveDivert.MayReturnTo(1847u, new HashSet<uint>(), new HashSet<uint>()));
        Assert.False(LiveDivert.MayReturnTo(1851u, new HashSet<uint> { 1851u }, new HashSet<uint>()));
        Assert.True(LiveDivert.MayReturnTo(1851u, new HashSet<uint> { 1851u }, new HashSet<uint> { 1851u }));
    }

    [Fact]
    public void AMobYouCannotGetToIsSkipped()
    {
        BOCCHI.MobFarmer.Services.UnreachableMobWatch watch = new();
        DateTime start = new(2026, 12, 19);
        Assert.False(watch.ShouldSkip(1, 40f, routeFailed: true, start));
        Assert.False(watch.ShouldSkip(1, 40f, routeFailed: true, start));
        Assert.False(watch.ShouldSkip(1, 40f, routeFailed: true, start));
        Assert.True(watch.ShouldSkip(1, 40f, routeFailed: true, start));

        Assert.False(watch.ShouldSkip(2, 40f, routeFailed: false, start));
        Assert.False(watch.ShouldSkip(2, 30f, routeFailed: false, start.AddSeconds(29)));
        Assert.False(watch.ShouldSkip(2, 30f, routeFailed: false, start.AddSeconds(58)));
        Assert.True(watch.ShouldSkip(2, 30f, routeFailed: false, start.AddSeconds(59)));
    }

    [Fact]
    public void OnlyATripWithoutARouteThatMayEndShortTriesAPartialPath()
    {
        const string noGround = "Could not reach ground within 15 yalms of <1, 2, 3> after 0 route attempt(s).";
        Assert.True(MappingTheRealmRoute.MayTryPartial(noGround, 5f, 15f, null));
        Assert.True(MappingTheRealmRoute.MayTryPartial("No MappingTheRealm route was found to T1252", 5f, null, null));
        Assert.True(MappingTheRealmRoute.MayTryPartial("The shard menu did not open. No alternative route was found to T1252", 5f, null, null));
        Assert.False(MappingTheRealmRoute.MayTryPartial("Movement stopped before reaching the destination", 5f, 15f, null));
        Assert.False(MappingTheRealmRoute.MayTryPartial(noGround, 25f, 15f, null));
        Assert.False(MappingTheRealmRoute.MayTryPartial(noGround, 1f, 0f, null));
        Assert.False(MappingTheRealmRoute.MayTryPartial(noGround, 2f, 15f, 1849));
    }

    [Fact]
    public void AnAethernetWindowIsClosedOnlyAfterItStaysOpen()
    {
        DateTime start = DateTime.UnixEpoch;
        DateTime? since = null;
        bool Check(double seconds, bool open) => MappingTheRealmRoute.IsWindowLeftOpen(open, start.AddSeconds(seconds), ref since);

        Assert.False(Check(0, false));
        Assert.False(Check(1, true));
        Assert.False(Check(3.5, true));
        Assert.False(Check(3.75, false));
        Assert.False(Check(5, true));
        Assert.False(Check(7.75, true));
        Assert.True(Check(8, true));
    }

    private static IMappingTheRealmIpc Mesh(Vector3? nearest, Vector3? floor = null) =>
        StandIn.For<IMappingTheRealmIpc>(m => m
            .Answers("IsMeshReady", true)
            .Answers("GetNearestPointOnMesh", _ => nearest)
            .Answers("GetFloor", _ => floor));

    [Fact]
    public void APotSpotIsNotMovedToGroundBesideIt()
    {
        Vector3 spot = new(341.44f, 96f, 194.75f);
        Vector3 under = spot with { Y = 95.9f };

        Assert.True(BOCCHI.Treasure.Services.TreasurePathing.TrySnapToNavmesh(spot, spot.Y, Mesh(under), out Vector3 pathable));
        Assert.Equal(under, pathable);
    }

    [Fact]
    public void AnAreaTripAimsAtTheGroundNearestItsTarget()
    {
        Vector3 spot = new(341.44f, 96f, 194.75f);
        Vector3 under = spot with { Y = 95.9f };
        Vector3 floor = spot with { Y = 60f };

        Assert.Equal(under, MappingTheRealmRoute.AreaTarget(spot, Mesh(under, floor)));
        Assert.Equal(floor, MappingTheRealmRoute.AreaTarget(spot, Mesh(null, floor)));
        Assert.Equal(spot, MappingTheRealmRoute.AreaTarget(spot, Mesh(null)));
    }

    [Fact]
    public void AStandSpotIsRandomInRangeAndClearOfOtherPlayers()
    {
        Vector3 npc = new(100f, 10f, 100f);
        Vector3 you = npc + new Vector3(0f, 0f, 20f);
        Vector3 other = npc + new Vector3(0f, 0f, 2.5f);
        Vector3[] others = StandingSpot.Others([PlayerAt(other), PlayerAt(you)], you);
        Assert.Equal([other], others);

        HashSet<Vector3> spots = [];
        for (int i = 0; i < 200; i++)
        {
            Vector3 spot = StandingSpot.Around(npc, you, others, p => p with { Y = npc.Y }, _ => true, 3.75f)[0];
            Assert.InRange(Vector3.Distance(spot, npc), StandingSpot.Nearest - 0.01f, 3.76f);
            Assert.True(Vector3.Distance(spot, other) >= StandingSpot.Room - 0.01f);
            spots.Add(spot);
        }

        Assert.True(spots.Count > 100);
    }

    [Fact]
    public void AStandSpotIsFoundBehindTheTargetAndInACrowd()
    {
        Vector3 npc = new(100f, 10f, 100f);
        Vector3 you = npc + new Vector3(0f, 0f, 20f);
        Vector3? OnlyBehind(Vector3 p) => p.Z < npc.Z ? p with { Y = npc.Y } : null;
        List<Vector3> crowd = [];
        for (int x = -5; x <= 5; x++)
        {
            for (int z = -5; z <= 5; z++)
            {
                crowd.Add(npc + new Vector3(x, 0f, z));
            }
        }

        for (int i = 0; i < 50; i++)
        {
            Assert.NotEmpty(StandingSpot.Around(npc, you, [], OnlyBehind, _ => true, 3.75f));
            Assert.NotEmpty(StandingSpot.Around(npc, you, crowd, p => p with { Y = npc.Y }, _ => true, 3.75f));
        }

        Assert.Empty(StandingSpot.Around(npc, you, [], p => p with { Y = npc.Y - 10f }, _ => true, 3.75f));
        Assert.Empty(StandingSpot.Around(npc, you, [], OnlyBehind, _ => false, 3.75f));
    }

    [Fact]
    public void AStandSpotIsPickedFromCloseByAndNeverReplacedByTheTargetItself()
    {
        Vector3 npc = new(100f, 10f, 100f);
        IChainManager manager = StandIn.For<IChainManager>(m => m.Answers("Manage", _ => Task.FromResult(ChainResult.Success())));
        int Trips() => ((StandIn)(object)manager).Calls.Count(c => c == "Manage");
        void Ask(MappingTheRealmTrip trip, float away)
        {
            ECommons.Throttlers.EzThrottler.Reset("Test::StandSpot");
            trip.GoToStandSpot(npc, npc + new Vector3(away, 0f, 0f), 3.75f, []);
        }

        MappingTheRealmTrip walk = Trip(manager, Ground(p => p with { Y = npc.Y }));
        Ask(walk, 60f);
        Assert.Equal(npc, walk.Target);
        Ask(walk, StandingSpot.ApproachRange);
        Ask(walk, StandingSpot.ApproachRange);
        Assert.InRange(Vector3.Distance(walk.Target, npc), StandingSpot.Nearest - 0.01f, 3.76f);
        Assert.Equal(2, Trips());

        Ask(Trip(manager, Ground(_ => null)), StandingSpot.ApproachRange);
        Assert.Equal(2, Trips());
    }

    [Fact]
    public void AStandSpotThatIsCutOffIsNeverWalkedTo()
    {
        Vector3 npc = new(100f, 10f, 100f);
        Vector3 you = npc + new Vector3(10f, 0f, 0f);
        IChainManager manager = StandIn.For<IChainManager>(m => m.Answers("Manage", _ => Task.FromResult(ChainResult.Success())));
        int Trips() => ((StandIn)(object)manager).Calls.Count(c => c == "Manage");
        List<Vector3> asked = [];
        MappingTheRealmTrip walk = Trip(manager, Ground(p => p with { Y = npc.Y }, spot =>
        {
            asked.Add(spot);
            return spot.X < npc.X ? spot : you;
        }));

        for (int i = 0; i < 200 && Trips() == 0; i++)
        {
            ECommons.Throttlers.EzThrottler.Reset("Test::StandSpot");
            walk.GoToStandSpot(npc, you, 3.75f, []);
        }

        Assert.Equal(1, Trips());
        Assert.True(walk.Target.X < npc.X);
        Assert.Equal(asked[^1], walk.Target);
    }

    [Fact]
    public void AStandSpotCheckForAnotherTargetIsDropped()
    {
        Vector3 first = new(100f, 10f, 100f);
        Vector3 second = new(300f, 10f, 300f);
        IChainManager manager = StandIn.For<IChainManager>(m => m.Answers("Manage", _ => Task.FromResult(ChainResult.Success())));
        MappingTheRealmTrip walk = Trip(manager, Ground(p => p with { Y = 10f }));

        ECommons.Throttlers.EzThrottler.Reset("Test::StandSpot");
        walk.GoToStandSpot(first, first + new Vector3(10f, 0f, 0f), 3.75f, []);
        walk.GoToStandSpot(second, second + new Vector3(10f, 0f, 0f), 3.75f, []);
        Assert.DoesNotContain("Manage", ((StandIn)(object)manager).Calls);

        walk.GoToStandSpot(second, second + new Vector3(10f, 0f, 0f), 3.75f, []);
        Assert.InRange(Vector3.Distance(walk.Target, second), StandingSpot.Nearest - 0.01f, 3.76f);
    }

    [Fact]
    public void AStoppedStandSpotCheckNeverStartsItsWalk()
    {
        Vector3 npc = new(100f, 10f, 100f);
        TaskCompletionSource<Vector3[]> path = new();
        IChainManager manager = StandIn.For<IChainManager>(m => m.Answers("Manage", _ => Task.FromResult(ChainResult.Success())));
        MappingTheRealmTrip walk = Trip(manager, StandIn.For<IMappingTheRealmIpc>(m => m
            .Answers("GetFloor", a => (Vector3)a[0]! with { Y = npc.Y })
            .Answers("CalculatePath", _ => path.Task)));

        ECommons.Throttlers.EzThrottler.Reset("Test::StandSpot");
        walk.GoToStandSpot(npc, npc + new Vector3(10f, 0f, 0f), 3.75f, []);
        Assert.True(walk.IsRunning);

        walk.Cancel();
        path.SetResult([npc]);
        Assert.False(walk.IsRunning);
        walk.GoToStandSpot(npc, npc + new Vector3(10f, 0f, 0f), 3.75f, []);
        Assert.DoesNotContain("Manage", ((StandIn)(object)manager).Calls);
    }

    private sealed class StandSpotWalk
    {
        public static readonly Vector3 Npc = new(100f, 10f, 100f);

        private readonly List<TaskCompletionSource<ChainResult>> trips = [];

        private readonly MappingTheRealmTrip walk;

        public StandSpotWalk(Func<Vector3, Vector3, Task<Vector3[]>> path, Func<bool>? busy = null)
        {
            IChainManager manager = StandIn.For<IChainManager>(m => m.Answers("Manage", _ =>
            {
                trips.Add(new TaskCompletionSource<ChainResult>());
                return trips[^1].Task;
            }));
            walk = Trip(manager, StandIn.For<IMappingTheRealmIpc>(m => m
                .Answers("GetFloor", a => (Vector3)a[0]! with { Y = Npc.Y })
                .Answers("CalculatePath", a => path((Vector3)a[0]!, (Vector3)a[1]!))), busy);
        }

        public int Trips => trips.Count;

        public bool HeadsForASpot => Trips > 0 && Vector3.Distance(walk.Target, Npc) is >= StandingSpot.Nearest - 0.01f and <= 3.76f;

        public void End(ChainResult result) => trips[^1].SetResult(result);

        public void Ask(float away, int times = 2)
        {
            for (int i = 0; i < times; i++)
            {
                ECommons.Throttlers.EzThrottler.Reset("Test::StandSpot");
                walk.GoToStandSpot(Npc, Npc + new Vector3(away, 0f, 0f), 3.75f, []);
            }
        }
    }

    private static Task<Vector3[]> Straight(Vector3 from, Vector3 to) => Task.FromResult<Vector3[]>([from, to]);

    private static Task<Vector3[]> LongWayRound(Vector3 from, Vector3 to) => Task.FromResult<Vector3[]>([from, from + new Vector3(0f, 0f, 60f), to]);

    [Fact]
    public void AStandSpotNearbyIsOneTrip()
    {
        StandSpotWalk walk = new(Straight);
        walk.Ask(35f, times: 6);
        Assert.Equal((1, true), (walk.Trips, walk.HeadsForASpot));
    }

    [Fact]
    public void AStandSpotIsSwitchedToOnceWhileWalking()
    {
        bool jumping = false;
        StandSpotWalk walk = new(Straight, () => jumping);
        walk.Ask(60f, times: 4);
        Assert.Equal((1, false), (walk.Trips, walk.HeadsForASpot));

        jumping = true;
        walk.Ask(38f, times: 4);
        Assert.Equal((1, false), (walk.Trips, walk.HeadsForASpot));

        jumping = false;
        walk.Ask(36f);
        Assert.Equal((2, true), (walk.Trips, walk.HeadsForASpot));
        walk.Ask(20f, times: 4);
        Assert.Equal(2, walk.Trips);
    }

    [Fact]
    public void ALongWayRoundToAStandSpotOnlyCountsAfterTheFirstTrip()
    {
        StandSpotWalk walk = new(LongWayRound);
        walk.Ask(35f, times: 6);
        Assert.Equal((1, false), (walk.Trips, walk.HeadsForASpot));

        walk.End(ChainResult.Success());
        walk.Ask(StandingSpot.ApproachRange);
        Assert.Equal((2, true), (walk.Trips, walk.HeadsForASpot));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATripThatIsStoppedOrFailsDuringACheckDropsTheStandSpot(bool stopped)
    {
        TaskCompletionSource<Vector3[]> path = new();
        Vector3 spot = default;
        StandSpotWalk walk = new((_, to) =>
        {
            spot = to;
            return path.Task;
        });
        walk.Ask(60f);
        walk.Ask(35f);
        walk.End(stopped ? ChainResult.Canceled() : ChainResult.Failure("no way there"));
        path.SetResult([spot]);
        walk.Ask(60f);
        Assert.Equal((2, false), (walk.Trips, walk.HeadsForASpot));
    }

    private static IGameObject PlayerAt(Vector3 position) =>
        StandIn.For<IPlayerCharacter>(p => p.Answers("Position", position));

    private static IMappingTheRealmIpc Ground(Func<Vector3, Vector3?> floor, Func<Vector3, Vector3>? pathEnd = null) =>
        StandIn.For<IMappingTheRealmIpc>(m => m
            .Answers("GetFloor", a => floor((Vector3)a[0]!))
            .Answers("CalculatePath", a => Task.FromResult<Vector3[]>([(pathEnd ?? (spot => spot))((Vector3)a[1]!)])));

    [Fact]
    public void ARegionTourCanStartAtAnyRegionAndKeepsItsOrder()
    {
        Assert.Equal([2, 3, 0, 1], LiveDivert.StartingAt([0, 1, 2, 3], 2));
        Assert.Equal([0, 1, 2, 3], LiveDivert.StartingAt([0, 1, 2, 3], 0));
        Assert.Equal([0, 1, 2, 3], LiveDivert.StartingAt([0, 1, 2, 3], 7));
    }

    [Fact]
    public void OldSavedMobsAreSwappedForTheirNewIds()
    {
        List<Mob> mobs = [Mob.Goobbue, Mob.Taurus, Mob.Taurus2];

        MobData.ReplaceLegacyMobs(mobs);

        Assert.Equal([Mob.Goobbue2, Mob.Taurus2], mobs);
    }

    [Theory]
    [InlineData(75, 74, false)]
    [InlineData(75, 75, true)]
    [InlineData(75, 100, true)]
    [InlineData(0, 100, false)]
    public void FateIsSkippedAtOrAboveTheProgressCutoff(int cutoff, byte progress, bool skipped)
    {
        FatesConfig config = new() { MaxFateProgressPercent = cutoff };

        Assert.Equal(skipped, config.ShouldSkipByProgress(progress));
    }

    [Fact]
    public void ADisabledPotIsStillDoneWhilePotsArePreferred()
    {
        FatesConfig config = new() { DisabledFateIds = [1976] };

        Assert.False(config.IsFateEnabledForIllegalMode(1976, isPotFate: true, preferPotFates: false));
        Assert.True(config.IsFateEnabledForIllegalMode(1976, isPotFate: true, preferPotFates: true));
        Assert.False(config.IsFateEnabledForIllegalMode(1976, isPotFate: false, preferPotFates: true));
    }

    [Fact]
    public void PotTimingOnlyAppliesWhenAPotSettingIsOnAndThePotIsKnown()
    {
        FatesConfig config = new();

        Assert.False(config.IsPotFallbackGatingEnabled(1976, false, false, false));
        Assert.False(config.IsPotFallbackGatingEnabled(0, false, true, true));
        Assert.True(config.IsPotFallbackGatingEnabled(1976, false, true, false));
        Assert.True(config.IsPotFallbackGatingEnabled(1976, false, false, true));
    }

    [Theory]
    [InlineData(2, 119, true)]
    [InlineData(2, 120, false)]
    [InlineData(2, 0, false)]
    [InlineData(0, 30, false)]
    public void APotWithTooLittleTimeLeftIsSkipped(int minimumMinutes, long secondsLeft, bool skipped)
    {
        PotsConfig config = new() { MinPotFateMinutesRemaining = minimumMinutes };

        Assert.Equal(skipped, config.ShouldSkipLivePot(secondsLeft));
    }

    [Fact]
    public void SearchingSettingsListsPagesAndTheCardsThatMatch()
    {
        (string, int?, string)[] index =
        [
            ("General", null, "General"),
            ("General", 2, "Return to camp after a hunt"),
            ("General", 6, "Return to camp if not raised"),
            ("Buffs", null, "Buffs"),
            ("Buffs", 0, "Automate buffs"),
        ];

        Dictionary<string, (int Hits, HashSet<int>? Cards)> found = ConfigRenderer.Match(index, "return");
        Assert.Equal(["General"], found.Keys);
        Assert.Equal(2, found["General"].Hits);
        Assert.Equal([2, 6], found["General"].Cards!);

        Assert.Null(ConfigRenderer.Match(index, "buffs")["Buffs"].Cards);
        Assert.Empty(ConfigRenderer.Match(index, "nothing like this"));
    }

    [Fact]
    public void TheSameLogLineInARowIsCountedNotRepeated()
    {
        DateTime now = new(2026, 11, 23, 12, 0, 0);
        BocchiLogBuffer buffer = new(() => now);

        buffer.Append(BocchiLogLevel.Info, "Chose FATE 1");
        buffer.Append(BocchiLogLevel.Info, "Chose FATE 1");
        buffer.Append(BocchiLogLevel.Info, "Chose FATE 2");

        IReadOnlyList<BocchiLogEntry> entries = buffer.Snapshot();
        Assert.Equal(2, entries.Count);
        Assert.Equal(2, entries[0].Count);
    }

    [Fact]
    public void TheReportLogStartsWithTheHeaderAndLeavesOutVerboseLines()
    {
        BocchiLogBuffer buffer = new();
        buffer.Append(BocchiLogLevel.Verbose, "Step started");
        buffer.Append(BocchiLogLevel.Warning, "Path step failed");

        string copied = buffer.FormatAll("BOCCHI 1.2.3");

        Assert.StartsWith("BOCCHI 1.2.3", copied);
        Assert.Contains("Path step failed", copied);
        Assert.DoesNotContain("Step started", copied);
    }

    [Fact]
    public void LogLinesKeepTheirNumberFormatsAndErrorsSayWhere()
    {
        BocchiLogBuffer buffer = new();
        BOCCHI.Services.Logging.CapturingPluginLog log = new(StandIn.For<Dalamud.Plugin.Services.IPluginLog>(), buffer);

        log.Debug("Stuck {Dist:F1}y from {Pos:F0}", 0.099975586f, new Vector3(-439.0463f, 115.82392f, 184.4665f));
        try
        {
            throw new InvalidOperationException("boom");
        }
        catch (InvalidOperationException ex)
        {
            log.Error(ex, "Route calc crashed");
        }

        IReadOnlyList<BocchiLogEntry> entries = buffer.Snapshot();
        Assert.Equal("Stuck 0.1y from <-439, 116, 184>", entries[0].Message);
        Assert.Contains("InvalidOperationException: boom @ ", entries[1].Message);
        Assert.Contains(nameof(LogLinesKeepTheirNumberFormatsAndErrorsSayWhere), entries[1].Message);
    }

    [Fact]
    public void ReportKeepsOnlyRelevantDalamudLinesAndCapsTheCombatPlugin()
    {
        List<string> lines =
        [
            "2026-11-29 10:30:13.102 +01:00 [INF] [BOCCHI] Chose FATE 1",
            "   at BOCCHI.Something()",
            "2026-11-29 10:30:13.200 +01:00 [INF] [OtherPlugin] not ours",
            "2026-11-29 10:30:13.300 +01:00 [DBG] [BOCCHI] [EzIPC Subscriber] Attempting to assign IPC method noise",
            "2026-11-29 10:30:13.400 +01:00 [WRN] [MappingTheRealm] no route",
            "2026-11-29 10:30:13.500 +01:00 [VRB] [WrathCombo] chatty",
        ];
        lines.AddRange(Enumerable.Range(0, BOCCHI.Services.Logging.DalamudLog.HelperEntries + 5)
            .Select(i => $"2026-11-29 10:31:00.{i % 1000:000} +01:00 [INF] [WrathCombo] line {i}"));

        List<string> kept = BOCCHI.Services.Logging.DalamudLog.Filter(lines, ["BOCCHI", "MappingTheRealm"], ["WrathCombo"]);

        Assert.Equal("2026-11-29 10:30:13.102 +01:00 [INF] [BOCCHI] Chose FATE 1\n   at BOCCHI.Something()", kept[0]);
        Assert.Contains(kept, x => x.Contains("no route"));
        Assert.DoesNotContain(kept, x => x.Contains("not ours") || x.Contains("noise") || x.Contains("chatty"));
        Assert.Equal(BOCCHI.Services.Logging.DalamudLog.HelperEntries, kept.Count(x => x.Contains("[WrathCombo]")));
        Assert.Contains(kept, x => x.EndsWith($"line {BOCCHI.Services.Logging.DalamudLog.HelperEntries + 4}"));
    }

    [Fact]
    public void ReportHidesNamesAndOtherCharactersTravelSettings()
    {
        string json = """
            { "UseMount": true, "MountId": 71, "SomethingPrivate": "x",
              "CharacterSettings": { "222": { "UseSprint": true } } }
            """;

        string travel = BOCCHI.Services.Logging.ReportText.TravelSettings(json, """{ "UseSprint": false, "MinimumGilReserve": 5000, "OtherPrivate": 1 }""");

        Assert.Contains("UseMount: true", travel);
        Assert.Contains("This character:\n  UseSprint: false\n  MinimumGilReserve: 5000\n", travel);
        Assert.DoesNotContain("OtherPrivate", travel);
        Assert.DoesNotContain("222", travel);
        Assert.DoesNotContain("SomethingPrivate", travel);
        Assert.Equal("Player (hidden) at C:\\Users\\(hidden)", BOCCHI.Services.Logging.ReportText.Scrub("Player Kage Bunshin at C:\\Users\\matti", ["Kage Bunshin", "matti"]));
    }

    [Fact]
    public void ReportListsOnlyChangedSettings()
    {
        BOCCHI.Config.Configuration configuration = new();
        configuration.AutomatorConfig.StayMountedWhileWaitingForCe = true;
        configuration.PotsConfig.PotSpawnLeadMinutes = 7;

        List<string> changed = BOCCHI.Services.Logging.ReportText.ChangedSettings(configuration);

        Assert.Contains("Automator.StayMountedWhileWaitingForCe=on", changed);
        Assert.Contains("Pots.PotSpawnLeadMinutes=7", changed);
        Assert.Equal(2, changed.Count);
    }

    [Fact]
    public async Task ARetriedStepStopsAtTheFirstSuccess()
    {
        int calls = 0;
        RetryStepMiddleware retry = new() { DelayMs = 0, MaxAttempts = 5 };

        StepResult result = await retry.InvokeAsync(
            new ChainContext("test", new NoServices()),
            new NamedStep(),
            () => Task.FromResult(++calls < 3 ? StepResult.Failure("not yet") : StepResult.Success()));

        Assert.True(result.IsSuccess);
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task ARetriedStepGivesUpAfterItsAttempts()
    {
        int calls = 0;
        RetryStepMiddleware retry = new() { DelayMs = 0, MaxAttempts = 4 };

        StepResult result = await retry.InvokeAsync(
            new ChainContext("test", new NoServices()),
            new NamedStep(),
            () =>
            {
                calls++;
                return Task.FromResult(StepResult.Failure("never"));
            });

        Assert.False(result.IsSuccess);
        Assert.Equal(4, calls);
    }

    private sealed class NamedStep : IStep
    {
        public Task<StepResult> ExecuteAsync(IChainContext context) => Task.FromResult(StepResult.Success());
    }

    private sealed class NoServices : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}
