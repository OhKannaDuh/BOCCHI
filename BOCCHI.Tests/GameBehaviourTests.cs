using System.Numerics;
using BOCCHI.Common.Services.Paths;
using BOCCHI.Common.Data.CriticalEncounters;
using BOCCHI.Common.Data.Goals;
using BOCCHI.Automator.Data;
using BOCCHI.Automator.Services;
using BOCCHI.Automator.Services.Goals;
using BOCCHI.Automator.Services.Paths;
using BOCCHI.Automator.Services.PotTreasure;
using BOCCHI.Automator.StateMachine.Handlers;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Fates;
using BOCCHI.Common.Data.MobFarmer;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Data.Zones.Implementations.SouthHorn;
using BOCCHI.Common.Services;
using BOCCHI.Fates.Services;
using BOCCHI.MobFarmer.Data;
using BOCCHI.MobFarmer.Services;
using BOCCHI.MobFarmer.StateMachine.Handlers;
using BOCCHI.Treasure.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;
using Ocelot.Extensions;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Services.Data;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;
using Ocelot.Services.Translation;
using Ocelot.States;
using Ocelot.Windows;
using Xunit;

namespace BOCCHI.Tests;

public class GameBehaviourTests
{
    [Fact]
    public void AMobThatFollowsYouToAWaitingSpotOutranksWaiting()
    {
        bool inCombat = true;
        AutomatorMemory memory = new();
        InCombatHandler handler = CombatHandler(memory, () => inCombat);

        memory.TryAdd(new GoalMemory(StandIn.For<IGoal>(g => g.Answers("GoalType", new FateGoal(new FateId(2073))))));
        WaitingForPotFateHandler waiting = new(
            memory,
            StandIn.For<IObjectTable>(o => o.Answers("LocalPlayer", StandIn.For<IPlayerCharacter>())),
            StandIn.For<ICondition>(),
            StandIn.For<IPathfinder>(),
            null!,
            StandIn.For<IFateRepository>(),
            OccultCrescent(z => z.Answers("IsPotFate", true).Answers("GetPotFateData", new List<ActivityData> { new(2073, System.Numerics.Vector3.Zero) })),
            new MappingTheRealmTrips(null!, null!, null!, null!, null!, null!, null!),
            null!);
        Assert.Equal(StatePriority.VeryHigh, waiting.GetScore());
        memory.TryAdd<WaitingForPotFateMemory>();
        Assert.True(handler.GetScore() > waiting.GetScore());

        memory.Forget<WaitingForPotFateMemory>();
        Assert.True(handler.GetScore() > waiting.GetScore());

        inCombat = false;
        Assert.Equal(StatePriority.Never, handler.GetScore());

        inCombat = true;
        Assert.Equal(StatePriority.High, handler.GetScore());
    }

    [Fact]
    public void LeavingThePotRingWalksBackOnYourSide()
    {
        System.Numerics.Vector3 pot = new(100f, 0f, 100f);
        System.Numerics.Vector3 you = new(125f, 0f, 100f);
        for (int i = 0; i < 50; i++)
        {
            System.Numerics.Vector3 back = NavigationApproach.GetPotPrepositionPosition(pot, you);
            float fromPot = System.Numerics.Vector3.Distance(back, pot);
            Assert.InRange(fromPot, NavigationConstants.PotPrepositionMinRadius - 0.01f, NavigationConstants.PotPrepositionMaxRadius + 0.01f);
            Assert.True(System.Numerics.Vector3.Distance(back, you) < NavigationConstants.MountMinDistance);
        }
    }

    [Fact]
    public void BeingInsideAnotherCeDoesNotStopFightingBack()
    {
        AutomatorMemory memory = new();
        memory.TryAdd(new GoalMemory(StandIn.For<IGoal>(g => g.Answers("GoalType", new FateGoal(new FateId(1977))))));
        InCombatHandler handler = CombatHandler(memory, () => true, new CriticalEncounterId(45));

        Assert.Equal(StatePriority.High, handler.GetScore());

        memory.Forget<GoalMemory>();
        memory.TryAdd(new GoalMemory(StandIn.For<IGoal>(g => g.Answers("GoalType", new CriticalEncounterGoal(new CriticalEncounterId(45))))));
        Assert.Equal(StatePriority.Never, handler.GetScore());
    }

    [Fact]
    public void AFightHandedOverByTheTreasureHuntOutranksReturning()
    {
        AutomatorMemory memory = new();
        InCombatHandler handler = CombatHandler(memory, () => true);

        memory.TryAdd<TreasureHuntSelfDefenceMemory>();

        Assert.True(handler.GetScore() > StatePriority.VeryHigh);
    }

    [Fact]
    public void TheElixirIsDrunkAgainRightAfterTheFirstPotChest()
    {
        IZoneProvider zones = StandIn.For<IZoneProvider>(z => z.Answers("GetZone", new SouthHorn(StandIn.For<IObjectTable>())));
        IPlayer player = StandIn.For<IPlayer>();
        FarmingPotChestsHandler handler = new(
            null!, null!, null!, StandIn.For<IPathfinder>(), null!, null!, player, zones,
            new PotTreasureHintTracker(StandIn.For<IChatGui>(), player, new QuietLog<PotTreasureHintTracker>()),
            null!, null!, new MappingTheRealmTrips(null!, null!, null!, null!, null!, null!, null!), null!,
            new AutomatorConfig(), null!, null!, null!,
            StandIn.For<IAutomatorContext>(c => c.Answers("IsPotsAndTreasure", true)),
            null!, null!,
            new PotChestLocationSyncService(new TreasureConfig { EnableSharedMaps = false }, zones, null!, new QuietLog<PotChestLocationSyncService>()),
            null!, new QuietLog<FarmingPotChestsHandler>());
        PotChestFarmMemory farm = PotChestFarmMemory.CreateSmart(new FateId(2073));
        farm.HasOpenedChest = true;

        handler.ResumeSearchOrBlind(farm);

        Assert.True(farm.OnRerollPool);
        Assert.Equal(PotChestFarmPhase.ElixirAtCenter, farm.Phase);
    }

    [Fact]
    public void LeftoverFirstPotSpotsAreDroppedOnceAChestIsOpened()
    {
        PotChestFarmMemory farm = PotChestFarmMemory.CreateSmart(new FateId(2073));
        farm.Candidates.Enqueue(default!);

        farm.DropFirstPotCandidates();
        Assert.Single(farm.Candidates);

        farm.HasOpenedChest = true;
        farm.DropFirstPotCandidates();
        Assert.Empty(farm.Candidates);

        farm.OnRerollPool = true;
        farm.Candidates.Enqueue(default!);
        farm.DropFirstPotCandidates();
        Assert.Single(farm.Candidates);
    }

    [Fact]
    public void MobFarmerStartsNoPullWhileTreasureSightIsDue()
    {
        bool sightDue = true;
        WaitingHandler waiting = new(
            new MobFarmerConfig { MinimumMobsToStartLoop = 0 },
            new MappingTheRealmTrips(null!, null!, null!, null!, null!, null!, null!),
            StandIn.For<IMobFarmer>(f => f.Answers("HoldPulls", _ => sightDue)),
            StandIn.For<IMobScanner>(s => s.Answers("InCombat", Array.Empty<IBattleNpc>()).Answers("NotInCombat", new[] { StandIn.For<IBattleNpc>() })),
            StandIn.For<ICondition>(),
            StandIn.For<IObjectTable>(),
            StandIn.For<IPlayer>(),
            new QuietLog<WaitingHandler>());

        Assert.Null(waiting.Handle());

        sightDue = false;
        Assert.Equal(FarmerPhase.Buffing, waiting.Handle());
    }

    [Fact]
    public void MobFarmerDoesNotStartWhileRebornIsLoaded()
    {
        RecordingCombat combat = new();
        MobFarmerService farmer = Farmer(combat, () => FarmerPhase.Waiting, rebornLoaded: true);

        farmer.Toggle();

        Assert.False(farmer.Running);
        Assert.Empty(combat.Calls);
    }

    [Fact]
    public void MobFarmerOnlyRunsTheRotationToTagAnEnemyUntilTheFight()
    {
        FarmerPhase phase = FarmerPhase.Gathering;
        RecordingCombat combat = new();
        MobFarmerService farmer = Farmer(combat, () => phase);
        farmer.Toggle();
        combat.Calls.Clear();

        farmer.Update();
        Assert.Empty(combat.Calls);

        farmer.RequestAiPull();
        farmer.Update();
        Assert.Equal(["enable", "tick"], combat.Calls);

        combat.Calls.Clear();
        farmer.Update();
        Assert.Equal(["disable"], combat.Calls);

        combat.Calls.Clear();
        phase = FarmerPhase.Fighting;
        farmer.Update();
        Assert.Equal(["tick"], combat.Calls);
    }

    [Fact]
    public void AQueuedReturnIsForgottenWhenAHuntTakesOver()
    {
        AutomatorMemory memory = new();
        memory.TryAdd(new ReturningStateMemory(TimeSpan.Zero));
        memory.TryAdd<WaitingForPotFateMemory>();

        IllegalModeActivityWork.ForgetLatchesForHunt(memory);

        Assert.False(memory.TryRemember<ReturningStateMemory>(out ReturningStateMemory _));
        Assert.False(memory.TryRemember<WaitingForPotFateMemory>(out WaitingForPotFateMemory _));
    }

    [Theory]
    [InlineData(0, 0, TriageStage.Raising)]
    [InlineData(4, 5, TriageStage.Waiting)]
    [InlineData(5, 5, TriageStage.Raising)]
    [InlineData(94, 5, TriageStage.Raising)]
    [InlineData(95, 5, TriageStage.TimedOut)]
    public void TriageWaitsForItsDelayAndTheDelayExtendsTheTimeout(int elapsedSeconds, int delaySeconds, TriageStage expected)
    {
        Assert.Equal(
            expected,
            TriageRules.Stage(TimeSpan.FromSeconds(elapsedSeconds), TimeSpan.FromSeconds(delaySeconds), TimeSpan.FromSeconds(90)));
    }

    [Fact]
    public void ReturnIsAllowedOnEveryTripExceptOnFoot()
    {
        Assert.True(MappingTheRealmRoute.ForCrescent(null).UseAetherytes);
        Assert.False(MappingTheRealmRoute.ForCrescent(MovementOptions.OnFoot).UseAetherytes);
        Assert.True(MappingTheRealmRoute.ForCrescent(MovementOptions.OnFoot).StayInZone);
    }

    [Fact]
    public void TripsSendMappingTheRealmsDefaults()
    {
        MovementOptions trip = MappingTheRealmRoute.ForCrescent(null);
        Assert.Equal((true, true, true), (trip.UseMount, trip.UseFlight, trip.UseAetherytes));
        Assert.Equal((true, true, true), (trip.UseAethernet, trip.UseWarps, trip.UseChocoboPorter));
        Assert.Equal((true, 0u, 30u), (trip.UseSprint, trip.MinMountDistance, trip.MinRunDistance));
        Assert.Equal((true, 1u, 0), (trip.UseMountRoulette, trip.MountId, trip.MinimumGilReserve));
        Assert.False(MappingTheRealmRoute.ForCrescent(MovementOptions.OnFoot).UseMount);
    }

    [Fact]
    public void CriticalEncounterRouteEndsInsideItsRing()
    {
        Vector3 from = new(-300, 70, -300);
        Vector3 ce = new(100, 70, 100);

        float ToRingCentre(float standRadius) =>
            Assert.IsType<Pathfind>(PathCalculator.Plan(from, ce, ceCombatRadius: 30f, ceStandRadius: standRadius).PathStepData).destination.Distance2D(ce);

        Assert.InRange(ToRingCentre(0f), 30f * 0.25f - 0.01f, 30f * 0.4f + 0.01f);
        Assert.InRange(ToRingCentre(8f), 8f * 0.25f - 0.01f, 8f * 0.4f + 0.01f);
    }

    [Fact]
    public void APotFateIsStillWantedWithDoFatesOffWhenAPotSettingIsOn()
    {
        AutomatorConfig settings = new() { ShouldDoFates = false, ShouldFarmPotChests = true, ShouldPrepositionToPots = false };
        FateScorer scorer = Scorer(settings, potFateId: 2073);

        Assert.True(scorer.Score(LiveFate(2073)).Value > 0f);
        Assert.Equal(0f, scorer.Score(LiveFate(2081)).Value);

        settings.ShouldFarmPotChests = false;
        Assert.Equal(0f, scorer.Score(LiveFate(2073)).Value);
    }

    private static InCombatHandler CombatHandler(AutomatorMemory memory, Func<bool> inCombat, CriticalEncounterId? insideCe = null, CriticalEncounter? startableCe = null, bool fillerHuntRunning = false) =>
        new(
            StandIn.For<IObjectTable>(o => o.Answers("LocalPlayer", StandIn.For<IPlayerCharacter>())),
            StandIn.For<ICondition>(c => c.Answers("get_Item", args => args[0] is ConditionFlag.InCombat && inCombat())),
            StandIn.For<IFateContext>(),
            StandIn.For<ICriticalEncounterContext>(c => c.Answers("GetCriticalEncounterId", insideCe).Answers("IsInCriticalEncounter", insideCe != null)),
            StandIn.For<IPathfinder>(),
            memory,
            null!,
            new TreasureConfig(),
            StandIn.For<IStartableCriticalEncounterFinder>(f => f.Answers("FindStartable", startableCe)),
            StandIn.For<ITreasureHunter>(h => h
                .Answers("get_ManagedByIllegalModeFiller", fillerHuntRunning)
                .Answers("get_Running", fillerHuntRunning)
                .Answers("get_Paused", false)),
            new QuietLog<InCombatHandler>());

    [Fact]
    public void OnlyAPotChestNearYourOwnRevealIsYours()
    {
        Vector3 reveal = new(0, 65, 670);

        Assert.True(PotTreasureIds.IsNearOwnReveal(new Vector3(17, 60, 675), reveal, 28f));
        Assert.False(PotTreasureIds.IsNearOwnReveal(new Vector3(60, 65, 670), reveal, 28f));
        Assert.False(PotTreasureIds.IsNearOwnReveal(new Vector3(0, 65, 670), null, 28f));
    }

    [Fact]
    public void TheTreasureHuntTriesToOutrunBeforeIllegalModeFights()
    {
        AutomatorMemory memory = new();

        Assert.Equal(StatePriority.Never, CombatHandler(memory, () => true, fillerHuntRunning: true).GetScore());

        memory.TryAdd<TreasureHuntSelfDefenceMemory>();
        Assert.NotEqual(StatePriority.Never, CombatHandler(memory, () => true, fillerHuntRunning: false).GetScore());
    }

    [Fact]
    public void LeavingAFateMidFightForACeIsNotHeldBackByTheFight()
    {
        AutomatorMemory memory = new();
        CriticalEncounter ce = (CriticalEncounter)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(CriticalEncounter));

        Assert.Equal(StatePriority.Never, CombatHandler(memory, () => true, startableCe: ce).GetScore());
        Assert.Equal(StatePriority.High, CombatHandler(memory, () => true).GetScore());
    }

    [Fact]
    public void AnAttackerOnTheWayToAFateIsOutrunBeforeItIsFought()
    {
        OutrunTimer outrun = new();
        DateTimeOffset start = DateTimeOffset.UtcNow;
        Assert.False(outrun.Update(true, start));
        Assert.True(outrun.Update(true, start + CombatRules.OutrunGrace));
        Assert.True(CombatRules.FightWhileTravelling(canFight: true, notOutrun: true, fightEnemiesYouCannotOutrun: true));
        Assert.False(CombatRules.FightWhileTravelling(canFight: true, notOutrun: true, fightEnemiesYouCannotOutrun: false));
        Assert.False(CombatRules.FightWhileTravelling(canFight: false, notOutrun: true, fightEnemiesYouCannotOutrun: true));
    }

    [Fact]
    public void TimeInsideAnotherFateDoesNotCountTowardsTheOutrunGrace()
    {
        OutrunTimer outrun = new();
        DateTimeOffset start = DateTimeOffset.UtcNow;
        Assert.False(outrun.Update(true, start));
        Assert.False(outrun.Update(false, start + TimeSpan.FromSeconds(9)));
        Assert.False(outrun.Update(true, start + CombatRules.OutrunGrace));
        Assert.True(outrun.Update(true, start + CombatRules.OutrunGrace * 2));
    }

    [Fact]
    public void MobFarmerSkipsSpotsSavedInTheOtherZone()
    {
        FarmSpot south = new() { Name = "south", Priority = 5, Territory = 1252 };
        FarmSpot north = new() { Name = "north", Priority = 1, Territory = 1346 };
        MobFarmerConfig config = new() { Spots = [south, north] };
        FarmerSpotSession session = new(
            config,
            StandIn.For<IPlayer>(),
            StandIn.For<IObjectTable>(),
            StandIn.For<IPartyList>(),
            StandIn.For<IClientState>(c => c.Answers("TerritoryType", 1346u)));

        session.Begin();

        Assert.Same(north, session.Current);
    }

    [Theory]
    [InlineData(true, 0f)]
    [InlineData(false, 100f)]
    public void MobFarmerFollowsYouOnlyWhenItMayLeaveTheSpot(bool stay, float expectedX)
    {
        System.Numerics.Vector3 at = System.Numerics.Vector3.Zero;
        FarmerSpotSession session = new(
            new MobFarmerConfig { StayAtFarmSpot = stay },
            StandIn.For<IPlayer>(p => p.Answers("Position", _ => at)),
            StandIn.For<IObjectTable>(),
            StandIn.For<IPartyList>(),
            StandIn.For<IClientState>());
        session.Begin();

        at = new(100f, 0f, 0f);
        session.FollowPlayer();

        Assert.Equal(expectedX, session.Origin.X);
    }

    private static MobFarmerService Farmer(RecordingCombat combat, Func<FarmerPhase> phase, bool rebornLoaded = false)
    {
        IStateMachine<FarmerPhase> machine = StandIn.For<IStateMachine<FarmerPhase>>(m => m.Answers("State", _ => phase()));
        IPlayer player = StandIn.For<IPlayer>();
        return new MobFarmerService(
            StandIn.For<IMobScanner>(),
            () => machine,
            StandIn.For<IPathfinder>(),
            player,
            OccultCrescent(),
            StandIn.For<IChatGui>(),
            StandIn.For<ICondition>(),
            new UIConfig(),
            StandIn.For<ITranslator<MainWindow>>(),
            StandIn.For<IAutomationModeGuard>(g => g.Answers("RebornBlocksStart", rebornLoaded)),
            combat,
            new FarmerSpotSession(new MobFarmerConfig(), player, StandIn.For<IObjectTable>(), StandIn.For<IPartyList>(), StandIn.For<IClientState>()),
            new QuietLog<MobFarmerService>());
    }

    private static FateScorer Scorer(AutomatorConfig settings, uint potFateId) =>
        new(
            settings,
            new FatesConfig { MaxFateProgressPercent = 75 },
            new PotsConfig(),
            OccultCrescent(zone => zone.Answers("IsPotFate", args => Convert.ToUInt32(args[0]) == potFateId)),
            StandIn.For<IObjectTable>(o => o.Answers("LocalPlayer", StandIn.For<IPlayerCharacter>())));

    private static IZoneProvider OccultCrescent(Action<StandIn>? zoneSetup = null)
    {
        IZone zone = StandIn.For<IZone>(z =>
        {
            z.Answers("IsOccultCrescentZone", true);
            zoneSetup?.Invoke(z);
        });
        return StandIn.For<IZoneProvider>(p => p.Answers("GetZone", zone));
    }

    private static Fate LiveFate(ushort id) =>
        new(
            new FateId(id),
            StandIn.For<IFate>(f => f
                .Answers("FateId", id)
                .Answers("Name", new SeString())
                .Answers("Progress", (byte)10)
                .Answers("TimeRemaining", 600L)));

    private sealed class RecordingCombat : IFarmerCombatController
    {
        public List<string> Calls { get; } = [];

        public bool IsActive => true;

        public void Prepare() => Calls.Add("prepare");

        public bool RetryPrepare() => false;

        public void EnableFighting() => Calls.Add("enable");

        public void Disable() => Calls.Add("disable");

        public void Tick() => Calls.Add("tick");

        public void Teardown() => Calls.Add("teardown");
    }
}
