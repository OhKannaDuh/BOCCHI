using BOCCHI.Automator.Data;
using BOCCHI.Automator.Services.PotTreasure;
using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Fates;
using BOCCHI.Common.Data.Goals;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using BOCCHI.Treasure.Services;
using Dalamud.Plugin.Services;
using Ocelot.Extensions;
using Ocelot.Lifecycle;
using Ocelot.Services.Logger;
using Ocelot.Services.Translation;
using Ocelot.Windows;

namespace BOCCHI.Automator.Services;

public class PotsTreasureService
(
    IAutomator automator,
    IAutomatorContext context,
    IAutomatorMemory memory,
    ITreasureHunter hunter,
    ICarrotHunter carrotHunter,
    IPotCycleTracker potCycle,
    IFateRepository fates,
    IZoneProvider zones,
    IGoalFactory goalFactory,
    IAutomationModeGuard modeGuard,
    IObjectTable objects,
    IChatGui chat,
    UIConfig uiConfig,
    PotsConfig potsConfig,
    ITranslator<MainWindow> translator,
    HuntSelfDefenceService selfDefence,
    ILogger<PotsTreasureService> logger
) : IPotsTreasureMode, IOnUpdate, IOnStop
{
    private static readonly TimeSpan TreasureRestartDelay = TimeSpan.FromMinutes(3);

    private static readonly TimeSpan ManualTreasureOverride = TimeSpan.FromMinutes(5);

    private readonly HashSet<uint> visitedTreasureNodes = [];

    private DateTimeOffset nextTreasureHuntAt = DateTimeOffset.MinValue;

    private DateTimeOffset forceTreasureUntil = DateTimeOffset.MinValue;

    private bool huntWasRunning;

    private uint ensuredPotFateId;

    private bool huntCarrots;

    private bool carrotsTried;

    public bool Running => context.IsPotsAndTreasure;

    public bool Paused { get; private set; }

    public bool ManagedByMobFarmer { get; private set; }

    public bool HuntsCarrots => huntCarrots;

    private bool managedIncludeHunt;

    private bool managedHuntStarted;

    public PotsTreasurePhase Phase { get; private set; } = PotsTreasurePhase.Off;

    public void OnStop()
    {
        if (Running)
        {
            StopHuntSession();
            automator.TogglePotsAndTreasure();
        }

        ResetTreasureLoop();
        Paused = false;
        Phase = PotsTreasurePhase.Off;
        ManagedByMobFarmer = false;
        managedIncludeHunt = false;
        managedHuntStarted = false;
    }

    public void Toggle(bool carrots = false)
    {
        if (Running)
        {
            StopHuntSession();
            automator.TogglePotsAndTreasure();
            ResetTreasureLoop();
            Paused = false;
            Phase = PotsTreasurePhase.Off;
            ManagedByMobFarmer = false;
            managedIncludeHunt = false;
            managedHuntStarted = false;
            return;
        }

        if (modeGuard.RebornBlocksStart())
        {
            return;
        }

        if (!hunter.IsTravelAvailable)
        {
            BocchiChat.PrintError(chat, uiConfig, translator.T(".automation.pots_treasure.requires_travel"));
            return;
        }

        modeGuard.EnsureExclusive(AutomationMode.PotsAndTreasure);

        if (hunter.Running)
        {
            hunter.Toggle();
        }

        automator.TogglePotsAndTreasure();
        huntCarrots = carrots;
        hunter.ManagedByPotsTreasure = true;
        ResetTreasureLoop();
        Paused = false;
        Phase = PotsTreasurePhase.DoingPots;
        ManagedByMobFarmer = false;
        logger.Info("Pots & Treasure mode started (carrots={Carrots})", carrots);
    }

    public bool StartManagedFromFarmer()
    {
        if (Running)
        {
            ManagedByMobFarmer = true;
            managedIncludeHunt = false;
            managedHuntStarted = false;
            Phase = PotsTreasurePhase.DoingPots;
            return true;
        }

        if (!hunter.IsTravelAvailable)
        {
            BocchiChat.PrintError(chat, uiConfig, translator.T(".automation.pots_treasure.requires_travel"));
            return false;
        }

        ManagedByMobFarmer = true;
        managedIncludeHunt = false;
        managedHuntStarted = false;
        automator.TogglePotsAndTreasure();
        hunter.ManagedByPotsTreasure = false;
        ResetTreasureLoop();
        Paused = false;
        Phase = PotsTreasurePhase.DoingPots;
        logger.Debug("Pots & Treasure: managed pot window for Mob Farmer");
        return Running;
    }

    public bool StartManagedHuntFromFarmer()
    {
        if (Running && ManagedByMobFarmer && managedIncludeHunt)
        {
            return true;
        }

        if (!hunter.IsTravelAvailable)
        {
            BocchiChat.PrintError(chat, uiConfig, translator.T(".automation.pots_treasure.requires_travel"));
            return false;
        }

        if (Running && !ManagedByMobFarmer)
        {
            return false;
        }

        ManagedByMobFarmer = true;
        managedIncludeHunt = true;
        managedHuntStarted = false;
        if (!Running)
        {
            automator.TogglePotsAndTreasure();
        }

        hunter.ManagedByPotsTreasure = true;
        ResetTreasureLoop();
        Paused = false;
        if (NeedsPotWork())
        {
            EnterPotPhase();
        }
        else
        {
            Phase = PotsTreasurePhase.Hunting;
            automator.SetSuspendedForTreasure(true);
        }

        logger.Debug("Pots & Treasure: managed timed hunt for Mob Farmer (pots interrupt)");
        return Running;
    }

    public void StopManagedFromFarmer()
    {
        if (!ManagedByMobFarmer)
        {
            return;
        }

        ManagedByMobFarmer = false;
        managedIncludeHunt = false;
        managedHuntStarted = false;
        if (Running)
        {
            StopHuntSession();
            automator.TogglePotsAndTreasure();
        }

        ResetTreasureLoop();
        Paused = false;
        Phase = PotsTreasurePhase.Off;
    }

    public void Pause()
    {
        if (!Running || Paused)
        {
            return;
        }

        Paused = true;
        SoftPauseMovement();
        logger.Info("Pots & Treasure paused");
    }

    public void Resume()
    {
        if (!Running || !Paused)
        {
            return;
        }

        Paused = false;
        logger.Info("Pots & Treasure resumed");
    }

    public void ResumeTreasureHunt()
    {
        if (!Running)
        {
            return;
        }

        Paused = false;
        forceTreasureUntil = DateTimeOffset.UtcNow + ManualTreasureOverride;
        nextTreasureHuntAt = DateTimeOffset.MinValue;
        EnterHuntPhase();
        logger.Info("Pots & Treasure: manually resumed treasure hunt");
    }

    public void Update()
    {
        if (!Running)
        {
            if (Phase != PotsTreasurePhase.Off || hunter.ManagedByPotsTreasure || ManagedByMobFarmer)
            {
                StopHuntSession();
                ResetTreasureLoop();
                Paused = false;
                Phase = PotsTreasurePhase.Off;
                ManagedByMobFarmer = false;
            }

            return;
        }

        // The hunt is paused for a fight; resuming it here would walk away from the mob mid-fight.
        if (selfDefence.Defending)
        {
            return;
        }

        // Don't Toggle here: Automator also turns the mode off when you leave, and the second one turns it back on.
        if (!zones.GetZone().IsOccultCrescentZone())
        {
            SoftPauseMovement();
            return;
        }

        if (automator.SuspendedForShopping)
        {
            SoftPauseMovement();
            return;
        }

        if (!ManagedByMobFarmer)
        {
            hunter.ManagedByPotsTreasure = true;
            CaptureFinishedTreasureHunt();
        }

        if (Paused)
        {
            SoftPauseMovement();
            return;
        }

        if (ManagedByMobFarmer)
        {
            if (NeedsPotWork())
            {
                EnterPotPhase();
                return;
            }

            if (managedIncludeHunt)
            {
                TickManagedHuntFromFarmer();
                return;
            }

            StopManagedFromFarmer();
            return;
        }

        // A used Fortune Carrot is lost if its chest isn't opened before leaving.
        bool carrotInUse = Phase == PotsTreasurePhase.HuntingCarrots
                           && !carrotHunter.Paused
                           && carrotHunter.Phase is CarrotHuntPhase.UsingItem or CarrotHuntPhase.WaitingForBunny or CarrotHuntPhase.OpeningBunny;
        bool needPots = !carrotInUse && NeedsPotWork();
        if (needPots)
        {
            EnterPotPhase();
        }
        else
        {
            EnterHuntPhase();
        }
    }

    private void SoftPauseMovement()
    {
        if (hunter.Running && !hunter.Paused)
        {
            hunter.Pause();
        }

        PauseCarrots();
        automator.SoftStopPathfinding();
    }

    private void PauseCarrots()
    {
        if (huntCarrots && carrotHunter.Running && !carrotHunter.Paused)
        {
            carrotHunter.Pause();
        }
    }

    private void EnterPotPhase()
    {
        bool leavingHunt = Phase != PotsTreasurePhase.DoingPots || automator.SuspendedForTreasure;
        Phase = PotsTreasurePhase.DoingPots;
        automator.SetSuspendedForTreasure(false);

        if (hunter.Running && !hunter.Paused)
        {
            hunter.Pause();
            logger.Debug("Pots & Treasure: paused hunt for pot window");
        }

        PauseCarrots();
        carrotsTried = false;

        if (leavingHunt)
        {
            memory.Forget<NavigationInterruptedMemory>();
            IllegalModeActivityWork.ForgetTravelLatches(memory);
            automator.SoftStopPathfinding();
            ensuredPotFateId = 0;
        }

        EnsureLivePotFateGoal();
    }

    private void EnsureLivePotFateGoal()
    {
        IZone zone = zones.GetZone();
        Fate? pot = fates.Snapshot().FirstOrDefault(f => zone.IsPotFate(f.Id.Value));
        if (pot == null)
        {
            ensuredPotFateId = 0;
            return;
        }

        if (memory.TryRemember<GoalMemory>(out GoalMemory existing)
            && existing.Goal.GoalType is FateGoal fateGoal
            && fateGoal.id.Value == pot.Id.Value)
        {
            ensuredPotFateId = pot.Id.Value;
            return;
        }

        if (ensuredPotFateId == pot.Id.Value
            && memory.TryRemember<GoalMemory>(out GoalMemory _))
        {
            return;
        }

        memory.Forget<GoalMemory>();
        memory.Forget<GoalPathStepMemory>();
        memory.Forget<NavigationInterruptedMemory>();
        memory.TryAdd(new GoalMemory(goalFactory.Fate(pot.Id)));
        ensuredPotFateId = pot.Id.Value;
        logger.Info(
            "Pots & Treasure: targeting live pot FATE {Id} ({Name})",
            pot.Id.Value,
            pot.Name);
    }

    private void TickManagedHuntFromFarmer()
    {
        Phase = PotsTreasurePhase.Hunting;
        ensuredPotFateId = 0;
        automator.SetSuspendedForTreasure(true);
        hunter.ManagedByPotsTreasure = true;

        if (!hunter.IsTravelReady)
        {
            return;
        }

        if (hunter.Paused)
        {
            hunter.Resume();
            huntWasRunning = true;
            managedHuntStarted = true;
            hunter.RecalculateRoute();
            logger.Debug("Pots & Treasure: resumed farmer timed hunt after pot");
            return;
        }

        if (hunter.Running)
        {
            huntWasRunning = true;
            managedHuntStarted = true;
            return;
        }

        if (!managedHuntStarted)
        {
            hunter.ConfigureManagedRun(visitedTreasureNodes);
            hunter.StartManaged();
            managedHuntStarted = hunter.Running;
            huntWasRunning = hunter.Running;
            if (managedHuntStarted)
            {
                logger.Debug("Pots & Treasure: started farmer timed hunt");
            }
            else
            {
                logger.Debug("Pots & Treasure: farmer timed hunt did not start — ending yield");
                StopManagedFromFarmer();
            }

            return;
        }

        logger.Debug("Pots & Treasure: farmer timed hunt finished — ending yield");
        StopManagedFromFarmer();
    }

    private void EnterHuntPhase()
    {
        Phase = PotsTreasurePhase.Hunting;
        ensuredPotFateId = 0;
        automator.SetSuspendedForTreasure(true);

        if (!hunter.IsTravelReady)
        {
            return;
        }

        if (huntCarrots && HuntCarrots())
        {
            Phase = PotsTreasurePhase.HuntingCarrots;
            return;
        }

        if (!hunter.Running)
        {
            if (DateTimeOffset.UtcNow < nextTreasureHuntAt)
            {
                return;
            }

            hunter.ConfigureManagedRun(visitedTreasureNodes);
            hunter.StartManaged();
            huntWasRunning = hunter.Running;
            logger.Debug("Pots & Treasure: started treasure hunt filler");
            return;
        }

        if (hunter.Paused)
        {
            hunter.Resume();
            huntWasRunning = true;
            hunter.RecalculateRoute();
            logger.Debug("Pots & Treasure: resumed treasure hunt where it left off");
        }
    }

    private bool HuntCarrots()
    {
        if (carrotsTried)
        {
            if (carrotHunter.Paused)
            {
                carrotHunter.Resume();
            }

            return carrotHunter.Running;
        }

        carrotsTried = true;
        if (!carrotHunter.StartManaged())
        {
            return false;
        }

        // Self-defence only watches one hunt; a paused Treasure Hunt would leave the carrot hunt undefended.
        if (hunter.Running)
        {
            hunter.Toggle();
        }

        return true;
    }

    private void StopHuntSession()
    {
        if (huntCarrots && carrotHunter.Running)
        {
            carrotHunter.Toggle();
        }

        huntCarrots = false;
        automator.SetSuspendedForTreasure(false);
        hunter.ManagedByPotsTreasure = false;
        if (hunter.Running)
        {
            hunter.Toggle();
        }
    }

    private bool NeedsPotWork()
    {
        if (DateTimeOffset.UtcNow < forceTreasureUntil)
        {
            return false;
        }

        if (memory.TryRemember<PotChestFarmMemory>(out PotChestFarmMemory _))
        {
            return true;
        }

        if (memory.TryRemember<PendingPotChestFarmMemory>(out PendingPotChestFarmMemory _))
        {
            return true;
        }

        if (objects.LocalPlayer?.StatusList.Has(PotTreasureIds.TreasureBuffStatusId) == true
            && !memory.TryRemember<PotChestFarmDoneMemory>(out PotChestFarmDoneMemory _))
        {
            return true;
        }

        if (memory.TryRemember<WaitingForPotFateMemory>(out WaitingForPotFateMemory _))
        {
            return true;
        }

        if (memory.TryRemember<GoalMemory>(out GoalMemory goal)
            && goal.Goal.GoalType is FateGoal fateGoal
            && zones.GetZone().IsPotFate(fateGoal.id.Value))
        {
            return true;
        }

        return PotFallbackWindow.PotWorkDue(
            zones.GetZone(),
            fates.Snapshot(),
            potCycle.Snapshot,
            DateTimeOffset.UtcNow,
            potsConfig.PotSpawnLeadMinutes);
    }

    private void CaptureFinishedTreasureHunt()
    {
        if (!huntWasRunning || hunter.Running)
        {
            huntWasRunning = hunter.Running;
            return;
        }

        IReadOnlySet<uint> checkedNodes = hunter.LastCompletedRunNodeIds;
        if (checkedNodes.Count > 0)
        {
            foreach (uint nodeId in checkedNodes)
            {
                visitedTreasureNodes.Add(nodeId);
            }

            nextTreasureHuntAt = DateTimeOffset.UtcNow + TreasureRestartDelay;
            logger.Info(
                "Pots & Treasure: treasure hunt completed {CheckedCount} nodes; {VisitedCount} visited this session. Restart after {Delay:mm\\:ss}.",
                checkedNodes.Count,
                visitedTreasureNodes.Count,
                TreasureRestartDelay);
        }
        else
        {
            nextTreasureHuntAt = DateTimeOffset.UtcNow + TreasureRestartDelay;
            logger.Info(
                "Pots & Treasure: treasure hunt stopped with no completed nodes; restart after {Delay:mm\\:ss}.",
                TreasureRestartDelay);
        }

        huntWasRunning = false;
    }

    private void ResetTreasureLoop()
    {
        visitedTreasureNodes.Clear();
        nextTreasureHuntAt = DateTimeOffset.MinValue;
        forceTreasureUntil = DateTimeOffset.MinValue;
        huntWasRunning = false;
        ensuredPotFateId = 0;
        carrotsTried = false;
    }
}
