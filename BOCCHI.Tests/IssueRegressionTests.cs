using BOCCHI.Common.Data;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using System.Numerics;
using BOCCHI.Automator.Services.Paths;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.SupportJobs;
using BOCCHI.Services.Shopping;
using BOCCHI.Treasure.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;
using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using BOCCHI.MobFarmer.Services;
using BOCCHI.Treasure.Hunt;
using Ocelot.Chain.Middleware.Step;
using Ocelot.Rotation.Services;
using Ocelot.Services.Gate;
using Xunit;

namespace BOCCHI.Tests;

public class IssueRegressionTests
{
    [Fact]
    public void EachClassIsBuiltUnderItsOwnTypeAndItsHooksSeeIt()
    {
        Ocelot.Registry.RegisterAssemblies(typeof(Ocelot.OcelotPlugin).Assembly);
        IServiceCollection collection = (IServiceCollection)Activator.CreateInstance(
            typeof(Ocelot.Services.OcelotServiceCollection),
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [null],
            null)!;
        collection.AddSingleton<IWiringShape, WiringCircle>();
        collection.AddSingleton<IWiringShape, WiringSquare>();

        using ServiceProvider services = collection.BuildServiceProvider();
        WiringCircle circle = services.GetRequiredService<WiringCircle>();

        Assert.Same(circle, services.GetServices<IWiringShape>().OfType<WiringCircle>().Single());
        Assert.Same(circle, services.GetServices<Ocelot.Lifecycle.IOnUpdate>().Single());
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public void AChasedRiderStaysMountedEvenWhenHideIsWanted(bool inCombat, bool mounted, bool onFoot)
    {
        ICondition conditions = StandIn.For<ICondition>(s => s.Answers("get_Item", args =>
            ((ConditionFlag)args[0]! == ConditionFlag.InCombat && inCombat)
            || ((ConditionFlag)args[0]! == ConditionFlag.Mounted && mounted)));
        IPlayer player = StandIn.For<IPlayer>();
        IPluginLog log = StandIn.For<IPluginLog>();
        NinjaHideTravelGate gate = new(
            new NinjaHideAssist(player, conditions, StandIn.For<ISupportJobFactory>(), log),
            StandIn.For<IObjectTable>(),
            player,
            conditions,
            new TreasureConfig(),
            StandIn.For<IVNavmeshIpc>(),
            StandIn.For<IPathfinder>(),
            log);
        typeof(NinjaHideTravelGate).GetProperty(nameof(NinjaHideTravelGate.Required))!.SetValue(gate, true);

        Assert.Equal(onFoot, gate.StayOnFoot());
    }

    [Theory]
    [InlineData("", true, 20 * 60)]
    [InlineData("", false, 30)]
    [InlineData("Insufficient OccultCrescent", false, 20 * 60)]
    public void AShoppingRunThatBuysNothingWaitsLonger(string message, bool spentNothing, int seconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(seconds), ShoppingService.CooldownAfter(message, spentNothing));
    }

    private interface IWiringShape;

    private sealed class WiringCircle : IWiringShape, Ocelot.Lifecycle.IOnUpdate
    {
        public void Update()
        {
        }
    }

    private sealed class WiringSquare : IWiringShape;

    private static readonly DateTimeOffset Start = new(2026, 11, 21, 12, 0, 0, TimeSpan.Zero);

    private static readonly AutoReviveState Dead = new(
        AcceptRaises: true,
        ReturnToCamp: true,
        ReturnDelaySeconds: 60,
        PromptOpen: true,
        RaisePending: false,
        PromptIsReturn: false,
        InForkedTower: false,
        ProtectedContent: false,
        SawAlive: true,
        DeadFor: TimeSpan.FromSeconds(90));

    [Theory]
    [InlineData(15, 12, true)]
    [InlineData(15, 15, true)]
    [InlineData(15, 16, false)]
    [InlineData(null, 30, true)]
    [InlineData(15, null, true)]
    public void AnAttackerIsFoughtOnlyWhenItIsNotAboveYourLevel(int? yours, int? attacker, bool fight)
    {
        Assert.Equal(fight, CombatRules.CanFight(yours, attacker));
    }

    [Fact]
    public void AMobYouCannotOutrunIsFoughtAfterTenSeconds()
    {
        OutrunTimer timer = new();

        Assert.False(timer.Update(true, Start));
        Assert.False(timer.Update(true, Start.AddSeconds(9)));
        Assert.True(timer.Update(true, Start.AddSeconds(10)));
    }

    [Fact]
    public void LeavingCombatRestartsTheOutrunCountdown()
    {
        OutrunTimer timer = new();
        timer.Update(true, Start);
        timer.Update(false, Start.AddSeconds(8));

        Assert.False(timer.Update(true, Start.AddSeconds(12)));
        Assert.True(timer.Update(true, Start.AddSeconds(22)));
    }

    [Fact]
    public void APendingRaiseIsAccepted()
    {
        (AutoReviveAction action, _) = AutoReviveRule.Decide(Dead with { RaisePending = true, DeadFor = TimeSpan.FromSeconds(3) });

        Assert.Equal(AutoReviveAction.AcceptRaise, action);
    }

    [Fact]
    public void ARaiseIsNotAcceptedWhenThatSettingIsOff()
    {
        (AutoReviveAction action, _) = AutoReviveRule.Decide(Dead with { RaisePending = true, AcceptRaises = false });

        Assert.Equal(AutoReviveAction.Nothing, action);
    }

    [Fact]
    public void YouAreNeverReturnedToCampFromForkedTowerOrACriticalEncounter()
    {
        (AutoReviveAction action, _) = AutoReviveRule.Decide(Dead with { ProtectedContent = true });

        Assert.Equal(AutoReviveAction.Nothing, action);
    }

    [Fact]
    public void NothingIsClickedInsideForkedTower()
    {
        Assert.Equal(AutoReviveAction.Nothing, AutoReviveRule.Decide(Dead with { InForkedTower = true, RaisePending = true }).Action);
        Assert.Equal(AutoReviveAction.Nothing, AutoReviveRule.Decide(Dead with { InForkedTower = true }).Action);
    }

    [Fact]
    public void ARaiseIsAcceptedInsideACriticalEncounter()
    {
        (AutoReviveAction action, _) = AutoReviveRule.Decide(Dead with { RaisePending = true, ProtectedContent = true });

        Assert.Equal(AutoReviveAction.AcceptRaise, action);
    }

    [Fact]
    public void YouAreNotReturnedIfThePluginNeverSawYouAlive()
    {
        (AutoReviveAction action, _) = AutoReviveRule.Decide(Dead with { SawAlive = false });

        Assert.Equal(AutoReviveAction.Nothing, action);
    }

    [Fact]
    public void ReturnWaitsForTheDelayThenHappens()
    {
        Assert.Equal(AutoReviveAction.Nothing, AutoReviveRule.Decide(Dead with { DeadFor = TimeSpan.FromSeconds(59) }).Action);
        Assert.Equal(AutoReviveAction.ReturnToCamp, AutoReviveRule.Decide(Dead with { DeadFor = TimeSpan.FromSeconds(60) }).Action);
    }

    [Fact]
    public void AReturnPromptIsNotTreatedAsARaise()
    {
        (AutoReviveAction action, _) = AutoReviveRule.Decide(
            Dead with { RaisePending = true, PromptIsReturn = true, ProtectedContent = true });

        Assert.Equal(AutoReviveAction.Nothing, action);
    }

    [Fact]
    public void NothingIsClickedWithoutAPrompt()
    {
        Assert.Equal(AutoReviveAction.Nothing, AutoReviveRule.Decide(Dead with { PromptOpen = false }).Action);
    }

    [Fact]
    public void ACurrencyDipOverSeveralReadsIsNotCountedAsIncome()
    {
        DeltaRateTracker tracker = new(() => TimeSpan.FromMinutes(5));
        tracker.SetCounting(true);
        foreach (long read in new long[] { 5000, 3000, 3000, 5000 })
        {
            tracker.RecordPositiveDelta(read);
        }

        Assert.Equal(0, tracker.GetHistory(TimeSpan.FromSeconds(15)).Sum());

        tracker.RecordPositiveDelta(5100);
        Assert.Equal(100f / 15 * 3600, tracker.GetHistory(TimeSpan.FromSeconds(15)).Sum(), 1);
    }

    [Fact]
    public void APromptOnlyMatchesItsOwnTemplate()
    {
        const string invite = "Join <string(lstr1)>'s party?";

        Assert.True(ReturnYesNo.MatchesTemplate("Join Some Player's party?", invite));
        Assert.False(ReturnYesNo.MatchesTemplate("Return to the base camp?", invite));
        Assert.True(ReturnYesNo.MatchesTemplate("Return to the base camp?", "Return to the base camp?"));
    }

    [Fact]
    public void ThePotWaitingRingStaysCloseToThePot()
    {
        Vector3 pot = new(100f, 7f, 100f);
        foreach (Vector3 from in new Vector3[] { pot, new(150f, 7f, 100f), new(115f, 7f, 100f) })
        {
            Vector3 position = NavigationApproach.GetPotPrepositionPosition(pot, from);

            Assert.InRange(Vector3.Distance(position, pot), NavigationConstants.PotPrepositionMinRadius - 0.01f, 20f + 0.01f);
            Assert.Equal(pot.Y, position.Y);
        }
    }

    [Theory]
    [InlineData(0, 3, 60, false)]
    [InlineData(3, 3, 0, true)]
    [InlineData(1, 3, 14, false)]
    [InlineData(1, 3, 15, true)]
    public void MobFarmerStartsAPullAtTheMinimumOrAfterTheTimeout(int free, int minimum, int waitedSeconds, bool start)
    {
        Assert.Equal(
            start,
            MobFarmerRules.ShouldStartPull(free, minimum, TimeSpan.FromSeconds(waitedSeconds), TimeSpan.FromSeconds(15)));
    }

    [Fact]
    public void MobFarmerPullsTheNearEnemyOnTheWayToTheSpot()
    {
        Assert.True(MobFarmerRules.PullOrder(fromYou: 5, fromSpot: 45) < MobFarmerRules.PullOrder(fromYou: 45, fromSpot: 5));
    }

    [Fact]
    public void AnEnemyMobFarmerGaveUpOnIsTriedAgainLater()
    {
        SkipList skips = new(TimeSpan.FromMinutes(5));
        DateTime now = Start.UtcDateTime;
        skips.Skip(42, now);

        Assert.True(skips.IsSkipped(42, now.AddMinutes(4)));
        Assert.False(skips.IsSkipped(42, now.AddMinutes(5)));
        Assert.False(skips.IsSkipped(7, now));
    }

    [Fact]
    public void TheLedgeCofferInSouthHornIsSkipped()
    {
        Assert.True(TreasureHuntPathOverrides.IsUnreachable(ZoneId.SouthHorn, 1842));
    }

    [Fact]
    public void TearingDownTheRotationSwitchesItOffAndForgetsIt()
    {
        RecordingRotation rotation = new();
        CombatRotationSession session = new([rotation], [], null!, new QuietLog<CombatRotationSession>());
        session.Prepare(new CombatRotationRecipe(JobRotationBackendKind.RotationSolverReborn, CombatAiKind.None));
        session.Enable(CombatActivity.Fate);

        session.Teardown();
        session.Enable(CombatActivity.Fate);

        Assert.False(session.ActiveRecipe.IsActive);
        Assert.Equal(["prepare", "enable", "teardown"], rotation.Calls);
    }

    [Fact]
    public void ALongFrameCountsInFull()
    {
        long left = GateService.Advance(0, TimeSpan.FromMilliseconds(1500), 1000, out bool due);

        Assert.True(due);
        Assert.Equal(TimeSpan.FromMilliseconds(500).Ticks, left);
    }

    [Fact]
    public void HighFrameRatesKeepTime()
    {
        long elapsed = 0;
        int frames = 0;
        bool due = false;
        while (!due)
        {
            elapsed = GateService.Advance(elapsed, TimeSpan.FromSeconds(1.0 / 144), 500, out due);
            frames++;
        }

        // 72 frames is 500 ms at 144 fps; one more allows for rounding.
        Assert.InRange(frames, 72, 73);
    }

    [Fact]
    public void RetryHasSafeDefaults()
    {
        RetryStepMiddleware retry = new();

        Assert.True(retry.DelayMs > 0);
        Assert.InRange(retry.MaxAttempts, 1, 1000);
    }

    private sealed class RecordingRotation : IJobRotationBackend
    {
        public List<string> Calls { get; } = [];

        public JobRotationBackendKind Kind => JobRotationBackendKind.RotationSolverReborn;

        public void Prepare(JobRotationSessionOptions options) => Calls.Add("prepare");

        public void Enable(CombatActivity activity) => Calls.Add("enable");

        public void Disable() => Calls.Add("disable");

        public void Refresh()
        {
        }

        public void Teardown() => Calls.Add("teardown");
    }
}
