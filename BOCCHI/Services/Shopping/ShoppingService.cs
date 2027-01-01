using BOCCHI.Automator.Data;
using BOCCHI.Common;
using BOCCHI.Common.Services.Paths;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Data.Goals;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Ipc.Knightshopper;
using BOCCHI.Common.Services;
using BOCCHI.MobFarmer.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Ocelot.Lifecycle;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;
using Ocelot.Services.Translation;
using Ocelot.Windows;
using System.Numerics;
using System.Text.RegularExpressions;

namespace BOCCHI.Services.Shopping;

public sealed class ShoppingService(
    ShoppingConfig config,
    IZoneProvider zones,
    IKnightshopperIpc knightshopper,
    IAutomationModeGuard modeGuard,
    IFateContext fates,
    ICriticalEncounterContext criticalEncounters,
    IAutomatorMemory memory,
    IAutomatorContext context,
    Func<IMobFarmer> farmerFactory,
    ICondition conditions,
    IPathfinder pathfinder,
    IPlayer player,
    MappingTheRealmTrips trips,
    IChatGui chat,
    UIConfig uiConfig,
    ITranslator<MainWindow> translator,
    ILogger<ShoppingService> logger
) : IShoppingService, IOnUpdate
{
    private static readonly TimeSpan DefaultBuyCooldown = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan InsufficientFundsCooldown = TimeSpan.FromMinutes(20);

    private readonly CampReturnSession campReturn = trips.CreateCampReturn("Shopping::Return");

    private IMobFarmer Farmer => farmerFactory();

    private Guid? operationId;
    private (int Silver, int Gold) moneyAtStart;
    private bool priorityClaimed;
    private bool forcedSession;
    private DateTimeOffset buyCooldownUntil = DateTimeOffset.MinValue;

    // Everything else waits for shopping, so a trip that never ends must give up.
    private static readonly TimeSpan MaxSession = TimeSpan.FromMinutes(10);

    private DateTimeOffset? activeSinceUtc;

    public bool IsActive =>
        priorityClaimed || operationId is not null || campReturn.HasChain || forcedSession;

    public UpdateLimit UpdateLimit =>
        new()
        {
            Mode = UpdateLimitMode.Milliseconds,
            Limit = 250
        };

    public void ForceStop()
    {
        if (!IsActive)
        {
            return;
        }

        logger.Debug("[Shopping] ForceStop");
        // Don't call NotifyShoppingEnded here: it would resume the hunts Emergency Stop is stopping.
        AbortShopping(resumeAutomation: false, cancelKnightshopper: true);
    }

    public bool TryForceStart(out string detail)
    {
        if (!knightshopper.IsAvailable)
        {
            detail = "Knightshopper isn’t loaded or ready.";
            return false;
        }

        IZone zone = zones.GetZone();
        if (!zone.IsOccultCrescentZone())
        {
            detail = "Not in Occult Crescent.";
            return false;
        }

        if (IsActive)
        {
            detail = DescribeStatus();
            return false;
        }

        if (ShouldDeferForActivity())
        {
            detail = "Busy with FATE/CE / pot wait / pot-chest farm — try again when idle.";
            return false;
        }

        if (knightshopper.IsBusy)
        {
            detail = "Knightshopper is already busy.";
            return false;
        }

        forcedSession = true;
        ClaimPriority();
        BeginReturnOrShop(zone);
        detail = zone.IsInBasecamp()
            ? "At base camp — starting Knightshopper."
            : "Returning to base camp, then Knightshopper.";
        return true;
    }

    public string DescribeStatus()
    {
        string phase = operationId is not null
            ? "Knightshopper running"
            : campReturn.HasChain
                ? "returning to base camp"
                : forcedSession || priorityClaimed
                    ? "preparing"
                    : "idle";

        string ks = operationId is { } id
            ? FormatKnightshopperStatus(id)
            : $"available={knightshopper.IsAvailable} busy={knightshopper.IsBusy}";

        IZone zone = zones.GetZone();
        Vector3 p = player.Position;
        return $"Shopping {phase} — zone={zone.ZoneId} camp={zone.IsInBasecamp()} "
            + $"forced={forcedSession} pos=<{p.X:0.##}, {p.Y:0.##}, {p.Z:0.##}> — {ks}";
    }

    public void Update()
    {
        if (!config.EnableAutoShop && !forcedSession)
        {
            if (IsActive)
            {
                AbortShopping(resumeAutomation: true, cancelKnightshopper: true);
            }

            return;
        }

        if (!knightshopper.IsAvailable)
        {
            if (IsActive)
            {
                AbortShopping(resumeAutomation: true, cancelKnightshopper: false);
            }

            return;
        }

        IZone zone = zones.GetZone();
        if (!zone.IsOccultCrescentZone())
        {
            if (IsActive)
            {
                AbortShopping(resumeAutomation: true, cancelKnightshopper: true);
            }

            return;
        }

        if (!IsActive)
        {
            activeSinceUtc = null;
        }
        else if (DateTimeOffset.UtcNow - (activeSinceUtc ??= DateTimeOffset.UtcNow) >= MaxSession)
        {
            logger.Warning("[Shopping] gave up after {Minutes} minutes — resuming automation", (int)MaxSession.TotalMinutes);
            activeSinceUtc = null;
            AbortShopping(resumeAutomation: true, cancelKnightshopper: true);
            buyCooldownUntil = DateTimeOffset.UtcNow + DefaultBuyCooldown + DefaultBuyCooldown;
            return;
        }

        if (operationId is { } activeId)
        {
            TickActiveOperation(activeId);
            return;
        }

        if (campReturn.HasChain || (forcedSession && priorityClaimed && operationId is null))
        {
            TickReturn();
            return;
        }

        if (forcedSession || context.HasRelicTargets)
        {
            return;
        }

        if (ShouldDeferForActivity())
        {
            return;
        }

        (int silver, int gold) = ActiveMoney();
        bool thresholdHit =
            (config.SilverThreshold > 0 && silver >= config.SilverThreshold)
            || (config.GoldThreshold > 0 && gold >= config.GoldThreshold);

        if (!thresholdHit || IsTriageActive() || IsMobFarmerBusy())
        {
            return;
        }

        if (DateTimeOffset.UtcNow < buyCooldownUntil)
        {
            return;
        }

        if (knightshopper.IsBusy)
        {
            return;
        }

        ClaimPriority();
        BeginReturnOrShop(zone);
    }

    private void BeginReturnOrShop(IZone zone)
    {
        if (zone.IsInBasecamp())
        {
            TryStartKnightshopper();
            return;
        }

        TickReturn();
    }

    private void TickReturn()
    {
        if (ShouldDeferForActivity())
        {
            logger.Debug("[Shopping] aborted — FATE/CE activity during Return");
            AbortShopping(resumeAutomation: true, cancelKnightshopper: true);
            return;
        }

        ClaimPriority();
        CampReturnSession.TickResult result = campReturn.Tick(blockedFromReturn: conditions[ConditionFlag.InCombat] || conditions[ConditionFlag.Unconscious]);

        switch (result)
        {
            case CampReturnSession.TickResult.Arrived:
                logger.Debug("[Shopping] Arrived at base camp");
                TryStartKnightshopper();
                return;
            case CampReturnSession.TickResult.Failed:
                logger.Debug("[Shopping] Return unfinished — retrying");
                return;
            default:
                return;
        }
    }

    private void TryStartKnightshopper()
    {
        if (knightshopper.IsBusy)
        {
            logger.Debug("[Shopping] Knightshopper busy after Return — waiting");
            return;
        }

        pathfinder.Stop();

        moneyAtStart = ActiveMoney();
        StartResponse start = knightshopper.Start(CurrencyId.OccultCrescent);
        if (!start.Started)
        {
            logger.Debug(
                "[Shopping] Knightshopper did not start: {Result} — {Message}",
                start.Result,
                start.Message);

            if (start.Result == StartResult.EmptyList)
            {
                BocchiChat.Print(chat, uiConfig, translator.T(".status.shopping_list_empty"));
            }

            // Without this wait, a refused request was tried again every tick.
            buyCooldownUntil = DateTimeOffset.UtcNow + CooldownAfter(start.Result);
            AbortShopping(resumeAutomation: true, cancelKnightshopper: false);
            return;
        }

        operationId = start.OperationId;
        ClaimPriority();
        logger.Debug("[Shopping] Knightshopper started op={OperationId}", start.OperationId);
    }

    private void TickActiveOperation(Guid activeId)
    {
        if (ShouldDeferForActivity())
        {
            logger.Debug("[Shopping] aborted — FATE/CE activity during Knightshopper run");
            AbortShopping(resumeAutomation: true, cancelKnightshopper: true);
            return;
        }

        PurchaseStatus status = knightshopper.GetStatus(activeId);
        if (status.IsFinished)
        {
            logger.Debug(
                "[Shopping] Knightshopper finished: {State} — {Message}",
                status.State,
                status.Message);
            FinishShopping(status.Message);
            return;
        }

        bool stillActive = knightshopper.IsRunning(activeId)
            || status.State is PurchaseState.Running or PurchaseState.CancellationRequested;
        if (!stillActive)
        {
            logger.Debug(
                "[Shopping] Knightshopper op lost: {State} — {Message}",
                status.State,
                status.Message);
            FinishShopping(status.Message);
            return;
        }

        ClaimPriority();
    }

    private bool ShouldDeferForActivity()
    {
        if (fates.IsInFate()
            || criticalEncounters.IsInCriticalEncounter()
            || criticalEncounters.IsRegisteredOrInCriticalEncounter()
            || (memory.TryRemember<GoalMemory>(out GoalMemory goal) && goal.Goal.GoalType is CriticalEncounterGoal))
        {
            return true;
        }

        return memory.TryRemember<WaitingForCriticalEncounterMemory>(out WaitingForCriticalEncounterMemory _)
               || memory.TryRemember<WaitingForForkedTowerMemory>(out WaitingForForkedTowerMemory _)
               || memory.TryRemember<CommittedCriticalEncounterMemory>(out CommittedCriticalEncounterMemory _)
               || memory.TryRemember<CommittedFateMemory>(out CommittedFateMemory _)
               || memory.TryRemember<WaitingForPotFateMemory>(out WaitingForPotFateMemory _)
               || memory.TryRemember<SuspendTravelForActivityMemory>(out SuspendTravelForActivityMemory _)
               || memory.TryRemember<PotChestFarmMemory>(out PotChestFarmMemory _)
               || memory.TryRemember<PendingPotChestFarmMemory>(out PendingPotChestFarmMemory _);
    }

    private void ClaimPriority()
    {
        if (priorityClaimed)
        {
            return;
        }

        priorityClaimed = true;
        modeGuard.EnsureExclusive(AutomationMode.Shopping);
        logger.Debug("[Shopping] soft-suspended other automation for shopping");
    }

    private void FinishShopping(string? finishMessage = null)
    {
        AbortShopping(resumeAutomation: true, cancelKnightshopper: false);

        TimeSpan cooldown = CooldownAfter(finishMessage, spentNothing: ActiveMoney() == moneyAtStart);
        buyCooldownUntil = DateTimeOffset.UtcNow + cooldown;

        if (cooldown == InsufficientFundsCooldown)
        {
            logger.Debug(
                "[Shopping] finished — nothing bought or insufficient Occult Crescent for buy list, cooldown {Minutes}m",
                InsufficientFundsCooldown.TotalMinutes);
        }
        else
        {
            logger.Debug("[Shopping] finished — cooldown {Seconds}s", DefaultBuyCooldown.TotalSeconds);
        }
    }

    private (int Silver, int Gold) ActiveMoney()
    {
        ZoneId zoneId = zones.GetZone().ZoneId;
        return (OccultCrescentHelper.GetActiveSilver(zoneId), OccultCrescentHelper.GetActiveGold(zoneId));
    }

    // With nothing left to buy the threshold stays met, so a short wait returned to camp every 30 s.
    internal static TimeSpan CooldownAfter(string? finishMessage, bool spentNothing) =>
        spentNothing || LooksLikeInsufficientFunds(finishMessage)
            ? InsufficientFundsCooldown
            : DefaultBuyCooldown;

    internal static TimeSpan CooldownAfter(StartResult refused) => refused switch
    {
        StartResult.Busy => TimeSpan.FromSeconds(5),
        StartResult.EmptyList => InsufficientFundsCooldown,
        _ => DefaultBuyCooldown,
    };

    private static bool LooksLikeInsufficientFunds(string? message)
    {
        if (string.IsNullOrEmpty(message))
        {
            return false;
        }

        if (message.Contains("Insufficient", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!message.Contains(nameof(CurrencyId.OccultCrescent), StringComparison.Ordinal))
        {
            return false;
        }

        Match counts = NeedHaveCounts.Match(message);
        return counts.Success
               && long.TryParse(counts.Groups[1].Value, out long need)
               && long.TryParse(counts.Groups[2].Value, out long have)
               && need > have;
    }

    private static readonly Regex NeedHaveCounts = new(
        @"(\d+)\D+(\d+)\.?\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private void AbortShopping(bool resumeAutomation, bool cancelKnightshopper)
    {
        bool hadPriority = priorityClaimed;
        Guid? id = operationId;
        operationId = null;
        priorityClaimed = false;
        forcedSession = false;
        campReturn.Cancel();
        pathfinder.Stop();

        if (cancelKnightshopper && id is { } cancelId)
        {
            knightshopper.Cancel(cancelId);
        }

        if (hadPriority && resumeAutomation)
        {
            modeGuard.NotifyShoppingEnded();
        }
    }

    private string FormatKnightshopperStatus(Guid id)
    {
        PurchaseStatus status = knightshopper.GetStatus(id);
        bool running = knightshopper.IsRunning(id);
        return $"op={id:N} running={running} state={status.State} "
            + $"item={status.CurrentIndex + 1}/{status.TotalItems} id={status.CurrentItemId} — {status.Message}";
    }

    private bool IsTriageActive() =>
        memory.TryRemember<PendingTriageMemory>(out PendingTriageMemory _)
        || memory.TryRemember<TriagingMemory>(out TriagingMemory _);

    private bool IsMobFarmerBusy() =>
        Farmer.Running && !Farmer.Suspended && !Farmer.CanAcceptYield;
}
