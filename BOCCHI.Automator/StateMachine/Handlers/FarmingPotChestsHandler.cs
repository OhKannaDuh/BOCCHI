using BOCCHI.Automator.Data;
using BOCCHI.Automator.Services;
using BOCCHI.Automator.Services.PotTreasure;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using BOCCHI.Common.Services.Paths;
using BOCCHI.Common.Targeting;
using BOCCHI.Treasure.ChainRecipes;
using BOCCHI.Treasure.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using ECommons.Throttlers;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Chain;
using Ocelot.Extensions;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Pathfinding.Extensions;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;
using Ocelot.States.Score;
using System.Numerics;
using ECommonsPlayer = ECommons.GameHelpers.Player;

namespace BOCCHI.Automator.StateMachine.Handlers;

public class FarmingPotChestsHandler
(
    IAutomatorMemory memory,
    IChainFactory chains,
    IChainManager chainManager,
    IPathfinder pathfinder,
    IObjectTable objects,
    ICondition conditions,
    IPlayer player,
    IZoneProvider zones,
    PotTreasureHintTracker hints,
    IPluginLog pluginLog,
    AutoRotationController autoRotation,
    MappingTheRealmTrips trips,
    AutomatorConfig automatorConfig,
    TreasureConfig treasureConfig,
    NinjaHideAssist ninjaHide,
    NinjaHideTravelGate hide,
    IAutomatorContext context,
    IFateContext fateContext,
    PandoraAutoOpenHold pandoraAutoOpen,
    IVNavmeshIpc vnav,
    PotChestLocationSyncService potChests,
    IDataManager data,
    ILogger<FarmingPotChestsHandler> logger
) : ScoreStateHandler<AutomatorState, StatePriority>(AutomatorState.FarmingPotChests)
{
    private const float ChestSearchRadius = 18f;

    private const float RevealSearchRadius = 28f;

    private const float PotChestHideApproachLead = 55f;

    private const float PotChestHideThreatEnterFloor = 18f;

    private static readonly TimeSpan ChestSpawnWait = TimeSpan.FromSeconds(45);

    private static readonly TimeSpan BuffWaitTimeout = TimeSpan.FromSeconds(25);

    private static readonly TimeSpan HintWaitTimeout = TimeSpan.FromSeconds(4);

    private static readonly TimeSpan SettleDelay = TimeSpan.FromMilliseconds(300);

    private static readonly TimeSpan PostBuffGrace = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan RevealSpawnGrace = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan RerollWait = TimeSpan.FromSeconds(12);

    private const int MaxElixirAttempts = 3;

    private Task<ChainResult>? activeChain;

    private readonly List<IGameObject> tickChests = [];

    private readonly List<IGameObject> tickReveals = [];

    private readonly List<Vector3> authoredSpots = [];

    private readonly List<Vector3> foreignSpots = [];

    private readonly MappingTheRealmTrip trip = trips.Create("PotChestFarm::Walk");

    private bool defendingInCombat;

    private Vector3? walkInTarget;

    private DateTimeOffset walkInSince;

    private readonly OutrunTimer outrun = new();

    public override StatePriority GetScore()
    {
        if (conditions[ConditionFlag.Unconscious])
        {
            return StatePriority.Never;
        }

        return memory.TryRemember<PotChestFarmMemory>(out PotChestFarmMemory _)
            ? StatePriority.High
            : StatePriority.Never;
    }

    public override void Enter()
    {
        base.Enter();
        autoRotation.DisableAi();
        chainManager.CancelAll();
        StopWalking();
        activeChain = null;
        outrun.Reset();
        walkInTarget = null;
        pandoraAutoOpen.Hold();
        hide.Clear();

        bool hasFarm = memory.TryRemember<PotChestFarmMemory>(out PotChestFarmMemory farm);
        logger.Debug(
            "Enter pot chest farm fate={Fate} mode={Mode} phase={Phase} remaining={Remaining}/{Total}",
            hasFarm ? farm.FateId.Value.ToString() : "?",
            hasFarm ? farm.Mode.ToString() : "?",
            hasFarm ? farm.Phase.ToString() : "?",
            hasFarm ? farm.RemainingChests : 0,
            hasFarm ? farm.TotalChests : 0);
    }

    public override void Exit(AutomatorState next)
    {
        base.Exit(next);
        chainManager.CancelAll();
        StopWalking();
        activeChain = null;
        tickChests.Clear();
        tickReveals.Clear();
        defendingInCombat = false;
        hide.Clear();
        ninjaHide.RestorePreviousGearsetIfNeeded();
        hints.Disarm();
        pandoraAutoOpen.Release();
    }

    public override void Handle()
    {
        if (!memory.TryRemember<PotChestFarmMemory>(out PotChestFarmMemory farm))
        {
            return;
        }

        bool inCombat = conditions[ConditionFlag.InCombat];
        // Don't fight inside another FATE: its mobs keep coming and got the pot NPC killed.
        bool insideOtherFate = fateContext.GetFateId() is { } fate && fate != farm.FateId;
        bool chased = outrun.Update(inCombat && !insideOtherFate, DateTimeOffset.UtcNow);
        // With combat set to None nothing would fight; standing still only gets you killed.
        bool fightAggro = inCombat
                          && !insideOtherFate
                          && automatorConfig.CombatAutorotation.UsesCombatAutomation()
                          && (KnowledgeThreat.CanFightAggro(objects) || chased);
        if (activeChain is { IsCompleted: false })
        {
            // Must come before the open and travel checks, or a mob attacking mid-open is not fought.
            if (fightAggro)
            {
                chainManager.CancelAll();
                StopWalking();
                activeChain = null;
            }
            else
            {
                if (farm.Phase == PotChestFarmPhase.OpeningReveal
                    || farm.Phase == PotChestFarmPhase.BlindSweep)
                {
                    hide.MaintainDuringInteract(PotHideDistances());
                }

                bool interrupt = false;
                if (farm.Mode == PotChestFarmMode.Smart
                    && farm.Phase is (PotChestFarmPhase.SearchingCandidates
                        or PotChestFarmPhase.ElixirAtCenter
                        or PotChestFarmPhase.OpeningReveal)
                    && hints.TryGetEventSince(farm.HintRevisionBaseline, out PotTreasureHintEvent travelHint)
                    && travelHint.Kind == PotTreasureHintKind.Hint)
                {
                    farm.HintRevisionBaseline = travelHint.Revision;
                    if (TryNarrowByHint(farm, travelHint)
                        && farm.Phase == PotChestFarmPhase.OpeningReveal)
                    {
                        farm.Phase = PotChestFarmPhase.SearchingCandidates;
                        farm.PhaseStartedUtc = DateTimeOffset.UtcNow;
                        farm.SettledAtUtc = DateTimeOffset.MinValue;
                    }

                    logger.Debug("Pot treasure: compass hint during travel — cancelling path to re-route");
                    interrupt = true;
                }

                if (!interrupt)
                {
                    return;
                }

                chainManager.CancelAll();
                StopWalking();
                activeChain = null;
            }
        }

        activeChain = null;

        if (fightAggro)
        {
            StopWalking();

            if (DismountAssist.TryDismount(conditions))
            {
                return;
            }

            if (!defendingInCombat)
            {
                defendingInCombat = true;
                autoRotation.EnableForSelfDefence();
                logger.Debug("Pot treasure: in combat — AI is fighting and dodging until it clears");
            }

            return;
        }

        if (defendingInCombat)
        {
            defendingInCombat = false;
            autoRotation.DisableAi();
            logger.Debug("Pot treasure: combat over — taking movement back for the chest search");
        }

        RefreshTickChests(farm);

        if (farm.Phase != PotChestFarmPhase.WaitingForBuff && !HasTreasureBuff())
        {
            if (TryFinishRevealAfterBuff(farm))
            {
                return;
            }

            logger.Info("Pot treasure: Cache Me If You Can gone — ending farm");
            FinishFarm();
            return;
        }

        farm.BuffLostUtc = DateTimeOffset.MinValue;

        if (farm.HoldingAfterBuffLoss)
        {
            farm.HoldingAfterBuffLoss = false;
            farm.RerollWaitStarted = false;
            logger.Info("Pot treasure: Cache Me back after the coffer — continuing (reroll)");
            ResumeSearchOrBlind(farm);
            return;
        }

        if (farm.Mode == PotChestFarmMode.Blind || farm.Phase == PotChestFarmPhase.BlindSweep)
        {
            HandleBlindSweep(farm);
            return;
        }

        switch (farm.Phase)
        {
            case PotChestFarmPhase.WaitingForBuff:
                HandleWaitingForBuff(farm);
                break;
            case PotChestFarmPhase.ElixirAtCenter:
                HandleElixirAtCenter(farm);
                break;
            case PotChestFarmPhase.SearchingCandidates:
                HandleSearchingCandidates(farm);
                break;
            case PotChestFarmPhase.OpeningReveal:
                HandleOpeningReveal(farm);
                break;
            default:
                FallBackToBlind(farm);
                break;
        }
    }

    private bool TryFinishRevealAfterBuff(PotChestFarmMemory farm)
    {
        if (farm.BuffLostUtc == DateTimeOffset.MinValue)
        {
            farm.BuffLostUtc = DateTimeOffset.UtcNow;
        }

        TimeSpan since = DateTimeOffset.UtcNow - farm.BuffLostUtc;
        if (since >= PostBuffGrace)
        {
            return false;
        }

        if (hints.TryGetEventSince(farm.HintRevisionBaseline, out PotTreasureHintEvent evt))
        {
            farm.HintRevisionBaseline = evt.Revision;
            if (evt.Kind == PotTreasureHintKind.CofferReveal)
            {
                farm.HoldingAfterBuffLoss = true;
                farm.HasOpenedChest = true;
            }
        }

        if (!TryAcquireReveal(farm, out IGameObject? reveal) || reveal == null)
        {
            if (!farm.HoldingAfterBuffLoss)
            {
                return since < RevealSpawnGrace;
            }

            if (!farm.RerollWaitStarted)
            {
                farm.RerollWaitStarted = true;
                farm.BuffLostUtc = DateTimeOffset.UtcNow;
                return true;
            }

            return since < RerollWait;
        }

        if (farm.Phase != PotChestFarmPhase.OpeningReveal)
        {
            farm.Phase = PotChestFarmPhase.OpeningReveal;
            logger.Debug("Pot treasure: Cache Me gone but a coffer is revealed — opening it before ending");
        }

        farm.HoldingAfterBuffLoss = true;
        farm.HasOpenedChest = true;

        if (DismountAssist.TryDismount(conditions, ReportDismount))
        {
            return true;
        }

        if (!CloseEnoughToOpen(reveal.Position))
        {
            if (!EnsurePathing(reveal.Position, allowRemount: false, baseId: reveal.BaseId))
            {
                logger.Warning(
                    "Pot treasure: no navmesh at revealed coffer {Pos:F0} — giving up on it",
                    reveal.Position);
                return false;
            }

            return true;
        }

        StopWalking();
        TryOpenChest(reveal, farm);
        return true;
    }

    private void ReportDismount(string detail) =>
        logger.Debug("Pot treasure: dismount {Detail}", detail);

    private void HandleWaitingForBuff(PotChestFarmMemory farm)
    {
        if (HasTreasureBuff())
        {
            hints.Arm();
            StopWalking();
            farm.Phase = PotChestFarmPhase.ElixirAtCenter;
            farm.PhaseStartedUtc = DateTimeOffset.UtcNow;
            farm.SettledAtUtc = DateTimeOffset.MinValue;
            farm.ElixirAttempts = 0;
            return;
        }

        if (DateTimeOffset.UtcNow - farm.PhaseStartedUtc >= BuffWaitTimeout)
        {
            logger.Info(
                "Pot treasure: no Cache Me If You Can after wait — ending farm (not selected or pot failed)");
            FinishFarm();
        }
    }

    private void HandleElixirAtCenter(PotChestFarmMemory farm)
    {
        if (hints.TryGetEventSince(farm.HintRevisionBaseline, out PotTreasureHintEvent evt))
        {
            if (evt.Kind == PotTreasureHintKind.BonusOffer)
            {
                farm.HintRevisionBaseline = evt.Revision;
                SwitchToRerollPool(farm);
                return;
            }

            if (evt.Kind == PotTreasureHintKind.Hint)
            {
                farm.SeedPool(BuildActivePool(farm));
                if (farm.Pool.Count == 0)
                {
                    logger.Warning("Pot treasure: no known chest locations for this pot — blind fallback");
                    FallBackToBlind(farm);
                    return;
                }

                if (!TryNarrowByHint(farm, evt))
                {
                    return;
                }

                farm.HintRevisionBaseline = hints.Revision;
                return;
            }

            farm.HintRevisionBaseline = evt.Revision;
        }

        if (farm.ElixirAttempts >= MaxElixirAttempts
            && DateTimeOffset.UtcNow - farm.PhaseStartedUtc >= HintWaitTimeout)
        {
            logger.Info("Pot treasure: no compass hint after elixir — blind fallback");
            FallBackToBlind(farm);
            return;
        }

        if (farm.ElixirAttempts < MaxElixirAttempts
            && (farm.ElixirAttempts == 0
                || DateTimeOffset.UtcNow - farm.PhaseStartedUtc >= HintWaitTimeout))
        {
            if (!InventoryItemAssist.Has(PotTreasureIds.MagicalElixirItemId, includeKeyItems: true))
            {
                logger.Info("Pot treasure: no Magical Elixir — blind fallback");
                FallBackToBlind(farm);
                return;
            }

            if (TryUseElixir(farm))
            {
                return;
            }
        }
    }

    private bool TryUseElixir(PotChestFarmMemory farm)
    {
        // The item has a 5 s recast; a shorter throttle spams it.
        if (!InventoryItemAssist.TryUse(
                PotTreasureIds.MagicalElixirItemId,
                "PotTreasure::MagicalElixir",
                5500,
                pluginLog,
                "Pot treasure",
                tryKeyItems: true))
        {
            return false;
        }

        farm.ElixirAttempts++;
        farm.PhaseStartedUtc = DateTimeOffset.UtcNow;
        farm.HintRevisionBaseline = hints.Revision;
        farm.ElixirHintOrigin = player.Position;

        farm.SettledAtUtc = DateTimeOffset.UtcNow;
        return true;
    }

    private void HandleSearchingCandidates(PotChestFarmMemory farm)
    {
        if (TryAcquireReveal(farm, out IGameObject? reveal) && reveal != null)
        {
            farm.Phase = PotChestFarmPhase.OpeningReveal;
            farm.PhaseStartedUtc = DateTimeOffset.UtcNow;
            TryOpenChest(reveal, farm);
            return;
        }

        if (FindUnopenedRevealNearPlayer(float.MaxValue) is { } liveDivert)
        {
            if (EzThrottler.Throttle("PotChestFarm::LiveDivert", 5000))
            {
                logger.Info(
                    "Pot treasure: live coffer at {Pos:F0} ({Dist:F0}y) — diverting off authored route",
                    liveDivert.Position,
                    player.Position.Distance2D(liveDivert.Position));
            }

            farm.Phase = PotChestFarmPhase.OpeningReveal;
            farm.PhaseStartedUtc = DateTimeOffset.UtcNow;
            if (!EnsurePathing(liveDivert.Position, allowRemount: false, skipIfOffMesh: false, baseId: liveDivert.BaseId))
            {
                TryOpenChest(liveDivert, farm);
            }

            return;
        }

        if (hints.TryGetEventSince(farm.HintRevisionBaseline, out PotTreasureHintEvent evt))
        {
            farm.HintRevisionBaseline = evt.Revision;

            if (evt.Kind == PotTreasureHintKind.BonusOffer)
            {
                SwitchToRerollPool(farm);
                return;
            }

            if (evt.Kind == PotTreasureHintKind.CofferReveal)
            {
                farm.Phase = PotChestFarmPhase.OpeningReveal;
                farm.PhaseStartedUtc = DateTimeOffset.UtcNow;
                return;
            }

            if (evt.Kind == PotTreasureHintKind.Hint)
            {
                if (!TryNarrowByHint(farm, evt))
                {
                    return;
                }
            }
        }

        while (farm.Candidates.Count > 0)
        {
            PotTreasureCandidate peek = farm.Candidates.Peek();
            if (IsChestOpened(peek.Position))
            {
                farm.Candidates.Dequeue();
                farm.WaitingForSpawnSince = DateTimeOffset.MinValue;
                farm.SettledAtUtc = DateTimeOffset.MinValue;
                farm.ElixirAttempts = 0;
                continue;
            }

            break;
        }

        if (farm.Candidates.Count == 0)
        {
            ResumeSearchOrBlind(farm);
            return;
        }

        Vector3 target = farm.Candidates.Peek().Position;
        IGameObject? live = FindUnopenedRevealNear(target) ?? FindUnopenedChestNear(target);
        Vector3 pathTarget = live?.Position ?? target;
        // Go to the snapped point; aiming at a spot off the mesh kept re-pathing in place.
        if (!TreasurePathing.TryResolvePathable(pathTarget, player.Position.Y, vnav, skipIfOffMesh: live == null, out Vector3 pathable))
        {
            logger.Warning(
                "Pot treasure: no navmesh at {Label} {Pos:F0} — skipping candidate ({Remaining} left)",
                farm.Candidates.Peek().Label,
                pathTarget,
                farm.Candidates.Count - 1);
            SkipCurrentCandidate(farm);
            return;
        }

        float distance = player.Position.Distance2D(pathable);

        // The chest only appears from close by; stopping 5 y away was too far.
        if (distance > OpenTreasureCofferChain.MaxOpenAttemptDistance && !ArrivedNear(pathable))
        {
            farm.SettledAtUtc = DateTimeOffset.MinValue;
            if (!EnsurePathing(pathTarget, arriveRadius: OpenTreasureCofferChain.MaxOpenAttemptDistance))
            {
                logger.Warning(
                    "Pot treasure: no navmesh at {Label} {Pos:F0} — skipping candidate ({Remaining} left)",
                    farm.Candidates.Peek().Label,
                    pathTarget,
                    farm.Candidates.Count - 1);
                SkipCurrentCandidate(farm);
            }

            return;
        }

        if (WalkingIn(pathable, distance))
        {
            farm.SettledAtUtc = DateTimeOffset.MinValue;
            return;
        }

        // Only stop a running trip: stopping a finished one forgets that it arrived, and it starts over.
        if (trip.IsRunning)
        {
            StopWalking();
        }
        if (farm.SettledAtUtc == DateTimeOffset.MinValue)
        {
            farm.SettledAtUtc = DateTimeOffset.UtcNow;
            return;
        }

        if (DateTimeOffset.UtcNow - farm.SettledAtUtc < SettleDelay)
        {
            return;
        }

        IGameObject? settledChest = FindChestNear(target) ?? FindRevealNear(player.Position);
        if (settledChest != null)
        {
            farm.Phase = PotChestFarmPhase.OpeningReveal;
            farm.PhaseStartedUtc = DateTimeOffset.UtcNow;
            TryOpenChest(settledChest, farm);
            return;
        }

        if (farm.ElixirAttempts < MaxElixirAttempts)
        {
            TryUseElixir(farm);
        }

        if (DateTimeOffset.UtcNow - farm.SettledAtUtc < HintWaitTimeout)
        {
            return;
        }

        SkipCurrentCandidate(farm);
    }

    // MTR may stop further out than asked; that is as close as it gets.
    private bool ArrivedNear(Vector3 target) => trip.Arrived && trip.Target.Distance2D(target) <= 2f;

    // A retried trip can stop up to 15 y out, and the chest only appears from close by.
    private bool WalkingIn(Vector3 pathable, float distance)
    {
        if (distance <= OpenTreasureCofferChain.MaxOpenAttemptDistance)
        {
            return false;
        }

        if (walkInTarget?.Distance2D(pathable) is not <= 2f)
        {
            walkInTarget = pathable;
            walkInSince = DateTimeOffset.UtcNow;
            pathfinder.PathfindAndMoveTo(new(pathable));
            return true;
        }

        TimeSpan walking = DateTimeOffset.UtcNow - walkInSince;
        if (walking < TimeSpan.FromSeconds(1) || (!pathfinder.IsIdle() && walking < TimeSpan.FromSeconds(10)))
        {
            return true;
        }

        if (!pathfinder.IsIdle())
        {
            pathfinder.Stop();
        }

        return false;
    }

    // MTR ignores a second request for the same spot, so open from where the trip stopped if that is in reach.
    private bool CloseEnoughToOpen(Vector3 coffer)
    {
        float distance = player.Position.Distance2D(coffer);
        return distance <= OpenTreasureCofferChain.PreferredOpenDistance
               || (distance <= OpenTreasureCofferChain.MaxOpenAttemptDistance && ArrivedNear(coffer));
    }

    private void SkipCurrentCandidate(PotChestFarmMemory farm)
    {
        if (farm.Candidates.Count > 0)
        {
            farm.Candidates.Dequeue();
        }

        farm.ElixirAttempts = 0;
        farm.SettledAtUtc = DateTimeOffset.MinValue;
        farm.WaitingForSpawnSince = DateTimeOffset.MinValue;
        farm.PhaseStartedUtc = DateTimeOffset.UtcNow;
        StopWalking();
    }

    private void HandleOpeningReveal(PotChestFarmMemory farm)
    {
        if (TryAcquireReveal(farm, out IGameObject? reveal) && reveal != null)
        {
            if (OpenTreasureCofferChain.IsOpenedOrLooted(reveal))
            {
                FinishReveal(farm, markOpened: true);
                return;
            }

            if (DismountAssist.TryDismount(conditions, ReportDismount))
            {
                return;
            }

            // 2D distance: the chest's height can read about -500, so in 3D you never got close enough.
            if (!CloseEnoughToOpen(reveal.Position))
            {
                if (!EnsurePathing(reveal.Position, allowRemount: false, baseId: reveal.BaseId))
                {
                    logger.Warning(
                        "Pot treasure: no navmesh at revealed coffer {Pos:F0} - resuming search",
                        reveal.Position);
                    FinishReveal(farm, markOpened: false);
                    return;
                }
                return;
            }

            StopWalking();
            TryOpenChest(reveal, farm);
            return;
        }

        if (hints.TryGetEventSince(farm.HintRevisionBaseline, out PotTreasureHintEvent evt)
            && evt.Kind == PotTreasureHintKind.Hint)
        {
            farm.HintRevisionBaseline = evt.Revision;
            if (TryNarrowByHint(farm, evt))
            {
                farm.Phase = PotChestFarmPhase.SearchingCandidates;
                farm.PhaseStartedUtc = DateTimeOffset.UtcNow;
                farm.SettledAtUtc = DateTimeOffset.MinValue;
                StopWalking();
            }

            return;
        }

        if (DateTimeOffset.UtcNow - farm.PhaseStartedUtc > TimeSpan.FromSeconds(15))
        {
            logger.Debug("Pot treasure: reveal timed out — resume search while Cache Me remains");
            ResumeSearchOrBlind(farm);
        }
    }

    private void FinishReveal(PotChestFarmMemory farm, bool markOpened)
    {
        StopWalking();
        if (markOpened)
        {
            farm.HasOpenedChest = true;
            logger.Debug(
                "Pot treasure: reveal already open — next candidate ({Remaining} left)",
                farm.Candidates.Count);
        }

        if (farm.Candidates.Count > 0)
        {
            farm.Candidates.Dequeue();
        }

        farm.ElixirAttempts = 0;
        farm.SettledAtUtc = DateTimeOffset.MinValue;
        farm.WaitingForSpawnSince = DateTimeOffset.MinValue;
        ResumeSearchOrBlind(farm);
    }

    private const int MaxHintReadings = 10;

    private void ResumeSearchOrBlind(PotChestFarmMemory farm)
    {
        farm.DropFirstPotCandidates();

        if (farm.Candidates.Count > 0)
        {
            farm.Phase = PotChestFarmPhase.SearchingCandidates;
            farm.PhaseStartedUtc = DateTimeOffset.UtcNow;
            farm.SettledAtUtc = DateTimeOffset.MinValue;
            return;
        }

        if (farm.HasOpenedChest)
        {
            if (!EnsureSecondChancePool(farm))
            {
                return;
            }

            if (farm.Pool.Count > 0 && farm.HintsApplied < MaxHintReadings && HasTreasureBuff())
            {
                logger.Debug(
                    "Pot treasure: second-chance set spent — re-reading from {Count} second-chance location(s)",
                    farm.Pool.Count);
                farm.NarrowTo(farm.Pool);
                return;
            }

            FallBackToBlind(farm);
            return;
        }

        if (farm.Pool.Count > 0 && farm.HintsApplied < MaxHintReadings && HasTreasureBuff())
        {
            logger.Debug(
                "Pot treasure: narrowed set spent — re-reading from {Count} spots",
                farm.Pool.Count);
            farm.NarrowTo(farm.Pool);
            return;
        }

        FallBackToBlind(farm);
    }

    private void HandleBlindSweep(PotChestFarmMemory farm)
    {
        while (farm.Chests.Count > 0)
        {
            Vector3 target = farm.Chests.Peek();
            if (IsChestOpened(target))
            {
                farm.Chests.Dequeue();
                farm.WaitingForSpawnSince = DateTimeOffset.MinValue;
                continue;
            }

            break;
        }

        if (farm.Chests.Count == 0)
        {
            FinishFarm();
            return;
        }

        Vector3 chestPosition = farm.Chests.Peek();
        IGameObject? liveChest = FindChestNear(chestPosition);
        Vector3 pathTarget = liveChest?.Position ?? chestPosition;
        if (!TreasurePathing.TryResolvePathable(pathTarget, player.Position.Y, vnav, skipIfOffMesh: liveChest == null, out Vector3 pathable))
        {
            SkipCurrentBlindChest(farm, pathTarget, "no navmesh at blind chest");
            return;
        }

        float distance = player.Position.Distance2D(pathable);

        if (liveChest == null)
        {
            if (farm.WaitingForSpawnSince == DateTimeOffset.MinValue)
            {
                farm.WaitingForSpawnSince = DateTimeOffset.UtcNow;
            }

            if (distance > OpenTreasureCofferChain.MaxOpenAttemptDistance && !ArrivedNear(pathable))
            {
                if (!EnsurePathing(chestPosition))
                {
                    SkipCurrentBlindChest(farm, chestPosition, "no navmesh at blind chest");
                }

                return;
            }

            if (WalkingIn(pathable, distance))
            {
                return;
            }

            if (trip.IsRunning)
            {
                StopWalking();
            }

            if (DateTimeOffset.UtcNow - farm.WaitingForSpawnSince >= ChestSpawnWait)
            {
                farm.Chests.Dequeue();
                farm.WaitingForSpawnSince = DateTimeOffset.MinValue;
            }

            return;
        }

        farm.WaitingForSpawnSince = DateTimeOffset.MinValue;

        if (!CloseEnoughToOpen(pathable))
        {
            if (!EnsurePathing(pathTarget, baseId: liveChest.BaseId))
            {
                SkipCurrentBlindChest(farm, pathTarget, "no navmesh at live blind chest");
            }
            return;
        }

        StopWalking();
        TryOpenChest(liveChest, farm);
    }

    private void SkipCurrentBlindChest(PotChestFarmMemory farm, Vector3 target, string reason)
    {
        if (farm.Chests.Count > 0)
        {
            farm.Chests.Dequeue();
        }

        farm.WaitingForSpawnSince = DateTimeOffset.MinValue;
        farm.SettledAtUtc = DateTimeOffset.MinValue;
        StopWalking();
        logger.Warning(
            "Pot treasure: {Reason} at {Pos:F0} - skipping blind chest ({Remaining} left)",
            reason,
            target,
            farm.Chests.Count);
    }

    private bool EnsurePathing(
        Vector3 destination,
        bool allowRemount = true,
        bool skipIfOffMesh = true,
        float arriveRadius = OpenTreasureCofferChain.PreferredOpenDistance,
        uint? baseId = null)
    {
        if (!ApplyNinjaHideGate(destination))
        {
            return true;
        }

        if (!TreasurePathing.TryResolvePathable(destination, player.Position.Y, vnav, skipIfOffMesh, out Vector3 pathable))
        {
            return false;
        }

        float distance = player.Position.Distance2D(pathable);
        if (distance <= arriveRadius)
        {
            if (trip.IsRunning)
            {
                StopWalking();
            }

            return true;
        }

        // Retry, don't skip: each pot has only this spot. MTR needs the cancel before it tries again.
        if (trip.Failed)
        {
            logger.Debug("Pot treasure: MappingTheRealm could not reach {Pos:F0} — retrying", pathable);
            trip.Cancel();
        }

        bool hideOnFoot = hide.Required && !hide.OutrunningOnMount;

        // Switching to walking within 15 y restarted the trip and dismounted you at every pot spot.
        if (trip.IsRunning && trip.Target.Distance2D(pathable) <= 1.5f && !hideOnFoot && !ninjaHide.IsStealthed)
        {
            return true;
        }

        // Never mount for short hops or while Hide is needed: mounting cancels Hide.
        bool mayMount = allowRemount
                        && distance > 15f
                        && !hideOnFoot
                        && !(ninjaHide.IsStealthed && !ninjaHide.TryEndStealthForTravel(hide.StillThreatened));
        // MTR finds no ground beside some pot chests and stopped 6 y short, so go to the chest itself.
        trip.Go(pathable, arriveRadius, mayMount ? null : MovementOptions.OnFoot, baseId, returnFirst: mayMount);
        return true;
    }

    private void TryOpenChest(IGameObject chest, PotChestFarmMemory farm)
    {
        potChests.Submit(farm.FateId.Value, ResolveIsReroll(chest.Position, farm), chest.Position);

        if (DismountAssist.TryDismount(conditions, ReportDismount) || ECommonsPlayer.IsJumping)
        {
            return;
        }

        Vector3 position = TreasurePathing.PathablePosition(chest.Position, player.Position.Y);
        // Pot chests are EventObj, not Treasure, so match them by base id.
        activeChain = chainManager.Manage(
            chains.Create("PotChestFarm::Open")
                .Then<OpenTreasureCofferChain, TreasureOpenTarget>(
                    new TreasureOpenTarget(position, PotTreasureIds.RevealCofferBaseIds))
        );
    }

    private bool ResolveIsReroll(Vector3 position, PotChestFarmMemory farm)
    {
        if (farm.OnRerollPool)
        {
            return true;
        }

        IZone zone = zones.GetZone();
        float nearestPrimary = NearestPadDistance(potChests.GetPrimaryPads(zone, farm.FateId.Value), position);
        float nearestReroll = NearestPadDistance(potChests.GetRerollPads(zone), position);
        if (nearestReroll == float.MaxValue)
        {
            return false;
        }

        if (nearestPrimary == float.MaxValue)
        {
            return true;
        }

        return nearestReroll + 2f < nearestPrimary;
    }

    private static float NearestPadDistance(IReadOnlyList<PotChestData> pads, Vector3 position)
    {
        float best = float.MaxValue;
        foreach (PotChestData pad in pads)
        {
            best = MathF.Min(best, position.Distance2D(pad.Position));
        }

        return best;
    }

    private bool TryAcquireReveal(PotChestFarmMemory farm, out IGameObject? reveal)
    {
        reveal = FindUnopenedRevealNear(player.Position);
        if (reveal != null)
        {
            return true;
        }

        if (farm.Candidates.Count > 0)
        {
            reveal = FindUnopenedRevealNear(farm.Candidates.Peek().Position)
                     ?? FindUnopenedChestNear(farm.Candidates.Peek().Position);
            return reveal != null;
        }

        return false;
    }

    private IGameObject? FindUnopenedRevealNear(Vector3 origin)
    {
        IGameObject? reveal = GameObjectNearest.Find2D(
            tickReveals,
            origin,
            RevealSearchRadius,
            o => o.IsTargetable);

        if (reveal == null)
        {
            // Pot chests can't be targeted until you are close; waiting for that left you standing 7 y away.
            IGameObject? untargetable = FindRevealNear(origin);
            if (untargetable != null
                && player.Position.Distance2D(untargetable.Position) <= OpenTreasureCofferChain.OffMeshFinishRange
                && !OpenTreasureCofferChain.IsOpenedOrLooted(untargetable))
            {
                return untargetable;
            }

            if (untargetable != null && EzThrottler.Throttle("PotChestFarm::RevealNotTargetable", 2000))
            {
                logger.Debug("Pot treasure: coffer on an authored spot is not targetable yet — waiting");
            }

            return null;
        }

        return OpenTreasureCofferChain.IsOpenedOrLooted(reveal) ? null : reveal;
    }

    private IGameObject? FindUnopenedRevealNearPlayer(float radius)
    {
        IGameObject? reveal = GameObjectNearest.Find2D(
            tickReveals,
            player.Position,
            radius,
            o => o.IsTargetable);

        return reveal != null && !OpenTreasureCofferChain.IsOpenedOrLooted(reveal) ? reveal : null;
    }

    private IGameObject? FindUnopenedChestNear(Vector3 position)
    {
        IGameObject? chest = FindChestNear(position);
        return chest != null && !OpenTreasureCofferChain.IsOpenedOrLooted(chest) ? chest : null;
    }

    private void StopWalking()
    {
        trip.Cancel();
        pathfinder.Stop();
    }

    private bool ApplyNinjaHideGate(Vector3? approachingDestination = null)
    {
        (float enter, float exit) = PotHideDistances();
        if (hide.Apply(enter, exit, approachingDestination is { } dest && ShouldHideForDestination(dest)))
        {
            return true;
        }

        trip.Cancel();
        return false;
    }

    private (float Enter, float Exit) PotHideDistances()
    {
        float enter = PotHideThreatEnterDistance();
        return (enter, Math.Max(treasureConfig.KnowledgeThreatExitDistance, enter));
    }

    private float PotHideThreatEnterDistance() =>
        Math.Max(treasureConfig.KnowledgeThreatEnterDistance, PotChestHideThreatEnterFloor);

    private bool ShouldHideForDestination(Vector3 destination)
    {
        if (KnowledgeThreat.TryFindIsleblazer(
                objects,
                player.Position,
                KnowledgeThreat.IsleblazerUnhideDistance,
                out _))
        {
            return false;
        }

        if (KnowledgeThreat.TryGetPlayerForayLevel(objects) is not int foray)
        {
            return false;
        }

        int hideAt = KnowledgeThreat.HideAtOrAbove(foray, treasureConfig.KnowledgeHideOffset);
        float lead = PotHideThreatEnterDistance()
                     + KnowledgeThreat.MountedThreatEnterBonus
                     + PotChestHideApproachLead;
        return KnowledgeThreat.TryFindThreat(objects, destination, hideAt, lead, out _, out _);
    }

    private bool TryNarrowByHint(PotChestFarmMemory farm, PotTreasureHintEvent evt)
    {
        Vector3 from = farm.ElixirHintOrigin ?? evt.Origin ?? player.Position;
        IEnumerable<PotTreasureCandidate> basis = farm.Candidates.Count > 0 ? farm.Candidates : farm.Pool;

        List<PotTreasureCandidate> survivors = PotTreasureFilter.Narrow(
            basis, from, evt.Direction, evt.Distance, PotTreasureFilter.OctantTolerance);

        string source = "narrowed";
        if (survivors.Count == 0)
        {
            survivors = PotTreasureFilter.Narrow(
                farm.Pool, from, evt.Direction, evt.Distance, PotTreasureFilter.OctantTolerance);
            source = "re-acquired";
        }

        // After a reload the hints can already be for the second chest, which has its own list of spots.
        if (survivors.Count == 0 && !farm.OnRerollPool && ShouldIncludeRerolls)
        {
            List<PotTreasureCandidate> secondChance = PotTreasureFilter.Narrow(
                PotTreasureFilter.BuildRerollPool(potChests.GetRerollPads(zones.GetZone())),
                from,
                evt.Direction,
                evt.Distance,
                PotTreasureFilter.OctantTolerance);
            if (secondChance.Count > 0 && TryActivateRerollPool(farm, markOpenedChest: true, narrowImmediately: false))
            {
                logger.Info("Pot treasure: hint only matches second-chance spots — switching to them");
                survivors = secondChance;
                source = "matched second-chance";
            }
        }

        if (survivors.Count == 0)
        {
            survivors = PotTreasureFilter.Narrow(
                farm.Pool, from, evt.Direction, evt.Distance, PotTreasureFilter.WideTolerance);
            source = "widened";
        }

        if (survivors.Count == 0)
        {
            farm.ElixirHintOrigin = null;
            if (farm.Candidates.Count > 0)
            {
                logger.Warning(
                    "Pot treasure: hint {Direction}/{Distance} matches no authored spot — ignoring it, "
                    + "keeping {Count} candidate(s)",
                    evt.Direction,
                    evt.Distance,
                    farm.Candidates.Count);
                return true;
            }

            logger.Warning(
                "Pot treasure: hint {Direction}/{Distance} matches no authored spot — blind fallback",
                evt.Direction,
                evt.Distance);
            FallBackToBlind(farm);
            return false;
        }

        farm.NarrowTo(survivors);
        logger.Debug(
            "Pot treasure: hint {Hint} {Direction}/{Distance} from {From:F0} — {Count} spot(s) {Source}, nearest {Label}",
            farm.HintsApplied,
            evt.Direction,
            evt.Distance,
            from,
            survivors.Count,
            source,
            survivors[0].Label);
        return true;
    }

    private void SwitchToRerollPool(PotChestFarmMemory farm)
    {
        if (!ShouldIncludeRerolls || farm.OnRerollPool)
        {
            return;
        }

        if (!TryActivateRerollPool(farm, markOpenedChest: true, narrowImmediately: true))
        {
            logger.Warning("Pot treasure: reroll offered but this zone has no second-chance chest locations");
            return;
        }

        logger.Info(
            "Pot treasure: second chest offered — switching to {Count} second-chance location(s)",
            farm.Pool.Count);
        DrinkElixirForSecondChance(farm);
    }

    // The first chest used up the elixir tries, so the second one was searched without hints.
    private void DrinkElixirForSecondChance(PotChestFarmMemory farm)
    {
        if (farm.Mode != PotChestFarmMode.Smart)
        {
            return;
        }

        StopWalking();
        farm.Phase = PotChestFarmPhase.ElixirAtCenter;
        farm.PhaseStartedUtc = DateTimeOffset.UtcNow;
        farm.SettledAtUtc = DateTimeOffset.MinValue;
        farm.ElixirAttempts = 0;
        farm.ElixirHintOrigin = null;
    }

    private bool EnsureSecondChancePool(PotChestFarmMemory farm)
    {
        if (farm.OnRerollPool && farm.Pool.Count > 0)
        {
            return true;
        }

        if (!ShouldIncludeRerolls)
        {
            logger.Info("Pot treasure: coffer opened and second-chance farming is off — ending farm");
            FinishFarm();
            return false;
        }

        if (!TryActivateRerollPool(farm, markOpenedChest: false, narrowImmediately: false))
        {
            logger.Warning("Pot treasure: coffer opened but this zone has no second-chance chest locations — ending farm");
            FinishFarm();
            return false;
        }

        logger.Info(
            "Pot treasure: first coffer opened — locking search to {Count} second-chance location(s)",
            farm.Pool.Count);
        DrinkElixirForSecondChance(farm);
        return true;
    }

    private bool TryActivateRerollPool(
        PotChestFarmMemory farm,
        bool markOpenedChest,
        bool narrowImmediately)
    {
        List<PotTreasureCandidate> reroll = PotTreasureFilter.BuildRerollPool(potChests.GetRerollPads(zones.GetZone()));
        if (reroll.Count == 0)
        {
            return false;
        }

        farm.OnRerollPool = true;
        if (markOpenedChest)
        {
            farm.HasOpenedChest = true;
        }

        farm.SeedPool(reroll);
        if (narrowImmediately)
        {
            farm.NarrowTo(reroll);
        }

        return true;
    }

    private List<PotTreasureCandidate> BuildActivePool(PotChestFarmMemory farm)
    {
        IZone zone = zones.GetZone();
        return farm.HasOpenedChest || farm.OnRerollPool
            ? PotTreasureFilter.BuildRerollPool(potChests.GetRerollPads(zone))
            : PotTreasureFilter.BuildPool(potChests.GetPrimaryPads(zone, farm.FateId.Value));
    }

    private bool ShouldIncludeRerolls =>
        context.IsPotsAndTreasure || automatorConfig.ShouldFarmRerollPotChests;

    private void FallBackToBlind(PotChestFarmMemory farm)
    {
        hints.Disarm();
        IZone zone = zones.GetZone();
        List<Vector3> positions = [];

        if (farm.HasOpenedChest || farm.OnRerollPool)
        {
            if (!ShouldIncludeRerolls)
            {
                logger.Info("Pot treasure: second-chance farming is off after a coffer — ending farm");
                FinishFarm();
                return;
            }

            positions.AddRange(potChests.GetRerollPads(zone).Select(c => c.Position));
            if (positions.Count == 0)
            {
                logger.Warning("Pot treasure: no second-chance locations left to sweep — ending farm");
                FinishFarm();
                return;
            }

            farm.OnRerollPool = true;
        }
        else
        {
            positions.AddRange(potChests.GetPrimaryPads(zone, farm.FateId.Value).Select(c => c.Position));

            if (ShouldIncludeRerolls)
            {
                positions.AddRange(potChests.GetRerollPads(zone).Select(c => c.Position));
            }
        }

        positions = positions
            .OrderBy(p => player.Position.Distance2D(p))
            .ToList();

        if (positions.Count == 0)
        {
            FinishFarm();
            return;
        }

        farm.BeginBlindFallback(positions);
        logger.Debug(
            "Pot treasure: blind sweep with {Count} positions ({Kind})",
            positions.Count,
            farm.HasOpenedChest || farm.OnRerollPool ? "second-chance only" : "pot + second-chance");
    }

    private void FinishFarm()
    {
        hints.Disarm();
        memory.Forget<PotChestFarmMemory>();

        // Without this the farm is started again on the next frame for as long as the buff lasts.
        if (HasTreasureBuff())
        {
            memory.TryAdd<PotChestFarmDoneMemory>();
        }
    }

    private bool HasTreasureBuff() =>
        player.PlayerCharacter?.StatusList.Has(PotTreasureIds.TreasureBuffStatusId) == true;

    private void EnsureAuthoredSpots(PotChestFarmMemory farm)
    {
        authoredSpots.Clear();

        IZone zone = zones.GetZone();
        authoredSpots.AddRange(potChests.GetPrimaryPads(zone, farm.FateId.Value).Select(c => c.Position));
        authoredSpots.AddRange(potChests.GetRerollPads(zone).Select(c => c.Position));

        foreignSpots.Clear();
        foreignSpots.AddRange(zone.GetTreasureData().Select(t => t.Position));
    }

    private void RefreshTickChests(PotChestFarmMemory farm)
    {
        EnsureAuthoredSpots(farm);
        tickChests.Clear();
        tickReveals.Clear();

        foreach (IGameObject obj in objects)
        {
            if (!obj.IsValid() || obj.IsDead)
            {
                continue;
            }

            if (PotTreasureIds.RevealCofferBaseIds.Contains(obj.BaseId))
            {
                if (!PotTreasureIds.IsNearOwnReveal(obj.Position, hints.OwnRevealAt, RevealSearchRadius))
                {
                    if (EzThrottler.Throttle("PotChestFarm::OtherPlayersChest", 30000))
                    {
                        logger.Debug("Pot treasure: ignoring a chest at {Pos:F0} that is not ours (no reveal message there)", obj.Position);
                    }

                    continue;
                }

                if (PotTreasureFilter.IsOnAuthoredPotSpot(obj.Position, authoredSpots, foreignSpots))
                {
                    tickReveals.Add(obj);
                }

                continue;
            }

            if (obj.ObjectKind != Dalamud.Game.ClientState.Objects.Enums.ObjectKind.Treasure)
            {
                continue;
            }

            // A normal coffer near a pot spot was opened and uploaded as the pot chest.
            if (data.GetExcelSheet<Lumina.Excel.Sheets.Treasure>().TryGetRow(obj.BaseId, out Lumina.Excel.Sheets.Treasure row)
                && TreasureCoffer.IsBronzeOrSilverSgb(row.SGB.RowId))
            {
                continue;
            }

            tickChests.Add(obj);
        }
    }

    // 2D distance: a pot chest's height can be wrong, and 3D then misses it.
    private IGameObject? FindChestNear(Vector3 position) =>
        GameObjectNearest.Find2D(tickChests, position, ChestSearchRadius);

    private IGameObject? FindRevealNear(Vector3 origin) =>
        GameObjectNearest.Find2D(tickReveals, origin, RevealSearchRadius);

    private bool IsChestOpened(Vector3 position) =>
        (FindChestNear(position) ?? FindRevealNear(position)) != null
        && FindUnopenedChestNear(position) == null
        && FindUnopenedRevealNear(position) == null;
}
