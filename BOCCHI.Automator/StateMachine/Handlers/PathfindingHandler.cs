using BOCCHI.Automator.Data;
using BOCCHI.Automator.Services;
using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Fates;
using BOCCHI.Common.Data.Goals;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using BOCCHI.Common.Services.Paths;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using Ocelot.Actions;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Chain;
using Ocelot.Extensions;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.Translation;
using Ocelot.States.Score;
using Ocelot.Windows;
using System.Numerics;

namespace BOCCHI.Automator.StateMachine.Handlers;

public class PathfindingHandler
(
    IAutomatorMemory memory,
    IPathStepExecutor pathStepExecutor,
    IChainManager manager,
    IObjectTable objects,
    IPathfinder pathfinder,
    ITargetManager targetManager,
    IZoneProvider zones,
    AutomatorConfig config,
    IMappingTheRealmIpc mtr,
    UIConfig uiConfig,
    ICondition conditions,
    IChatGui chat,
    ITranslator<MainWindow> translator,
    AutoRotationController autoRotation,
    ILogger<PathfindingHandler> logger
) : ScoreStateHandler<AutomatorState, StatePriority>(AutomatorState.Pathfinding)
{
    private static readonly TimeSpan MountBeforePauseTimeout = TimeSpan.FromSeconds(8);

    private static readonly TimeSpan RouteUnreachableSkipTtl = TimeSpan.FromSeconds(90);

    private const int MaxRoutingRetries = 3;

    private Task<ChainResult>? currentPathTask;

    private string? pendingPauseReason;

    private DateTime mountBeforePauseDeadline = DateTime.MinValue;

    private int consecutiveRoutingFails;

    private const int MaxFailedRouteSteps = 2;

    // A plan is always rebuilt after a failed step, so an unreachable goal would otherwise be retried forever.
    private int failedRouteSteps;

    public override void Enter()
    {
        base.Enter();
        targetManager.Target = null;
        autoRotation.DisableAi();
    }

    public override void Exit(AutomatorState next)
    {
        base.Exit(next);

        if (next == AutomatorState.Returning)
        {
            currentPathTask = null;
            PathStepSoftStop.Cancel(manager);
            pathfinder.Stop();
            return;
        }

        if (memory.TryRemember<NavigationInterruptedMemory>(out NavigationInterruptedMemory _))
        {
            currentPathTask = null;
            pendingPauseReason = null;
            PathStepSoftStop.Cancel(manager);
            return;
        }

        ResetPathfinding();
    }

    public override StatePriority GetScore()
    {
        if (memory.TryRemember<ApplyingBuffsMemory>(out ApplyingBuffsMemory _))
        {
            return StatePriority.Never;
        }

        if (memory.TryRemember<SuspendTravelForActivityMemory>(out SuspendTravelForActivityMemory _))
        {
            return StatePriority.Never;
        }

        if (memory.TryRemember<PotChestFarmMemory>(out PotChestFarmMemory _)
            || memory.TryRemember<PendingPotChestFarmMemory>(out PendingPotChestFarmMemory _))
        {
            return StatePriority.Never;
        }

        return memory.TryRemember<GoalPathStepMemory>(out GoalPathStepMemory _) ? StatePriority.High : StatePriority.Never;
    }

    public override void Handle()
    {
        if (objects.LocalPlayer is not { } player)
        {
            return;
        }

        if (pendingPauseReason != null && FinishMountBeforePause())
        {
            return;
        }

        if (!memory.TryRemember<GoalPathStepMemory>(out GoalPathStepMemory path))
        {
            ResetPathfinding();
            return;
        }

        path.Update();

        if (path.RoutingFailed && currentPathTask == null)
        {
            if (path.PlanError != null)
            {
                logger.Error(path.PlanError, "Route calc crashed");
            }

            consecutiveRoutingFails++;
            if (consecutiveRoutingFails < MaxRoutingRetries)
            {
                logger.Warning(
                    "Route calc failed (attempt {Attempt}/{Max}) — retrying",
                    consecutiveRoutingFails,
                    MaxRoutingRetries);
                currentPathTask = null;
                pendingPauseReason = null;
                memory.Forget<GoalPathStepMemory>();
                memory.Forget<BaseTeleportDelayMemory>();
                return;
            }

            string message = translator.T(".automation.automator.path_routing_failed");
            BocchiChat.PrintError(chat, uiConfig, message);
            DropUnreachableGoal(message);
            return;
        }

        if (!path.RoutingFailed && (path.GetNextPathStep() != null || path.IsEmptyPlan))
        {
            consecutiveRoutingFails = 0;
        }

        if (path.PauseWhenPlanCompletes && path.IsEmptyPlan && currentPathTask == null)
        {
            BeginMountThenPause(TeleportOnlyMessage("no travel steps left"));
            return;
        }

        if (currentPathTask != null)
        {
            if (currentPathTask.IsCompleted)
            {
                if (currentPathTask.Status == TaskStatus.RanToCompletion)
                {
                    ChainResult result = currentPathTask.Result;
                    if (result.IsSuccess)
                    {
                        logger.Debug("Finished current task step...");
                        failedRouteSteps = 0;
                        PathStepKind completedKind = path.GetNextPathStep()?.Kind ?? PathStepKind.Pathfind;
                        path.DequeuePathStep();

                        if (path.PauseWhenPlanCompletes
                            && path.GetNextPathStep() == null
                            && completedKind is PathStepKind.Return)
                        {
                            currentPathTask = null;
                            memory.Forget<BaseTeleportDelayMemory>();
                            BeginMountThenPause(TeleportOnlyMessage("arrived at aetheryte"));
                            return;
                        }
                    }
                    else if (result.IsCanceled)
                    {
                        ReplanAfterPathCancel("Path step canceled");
                        return;
                    }
                    else
                    {
                        logger.Warning("Path step failed: {Error}", result.ErrorMessage ?? "unknown");
                        pathfinder.Stop();

                        if (++failedRouteSteps >= MaxFailedRouteSteps)
                        {
                            DropUnreachableGoal("MappingTheRealm could not reach it");
                            return;
                        }

                        path.DequeuePathStep();
                    }
                }
                else if (currentPathTask.IsCanceled)
                {
                    ReplanAfterPathCancel("Path step task canceled");
                    return;
                }
                else
                {
                    logger.Warning("Path step task faulted");
                    pathfinder.Stop();
                }

                currentPathTask = null;
            }

            return;
        }

        if (currentPathTask == null && path.GetNextPathStep() is { } step)
        {
            if (step.PathStepData is Return)
            {
                logger.Debug("Handing off return step to ReturningHandler...");
                memory.TryAdd(new ReturningStateMemory(ReturnDelay.Roll(config)));
                path.DequeuePathStep();

                if (path.PauseWhenPlanCompletes && path.GetNextPathStep() == null)
                {
                    BeginMountThenPause(TeleportOnlyMessage("returned to camp"));
                }

                return;
            }

            if (step.PathStepData is Pathfind)
            {
                // A route started while Return is still casting sets off from where Return was cast.
                if (memory.TryRemember<ReturningStateMemory>(out ReturningStateMemory _))
                {
                    return;
                }

                if (zones.GetZone().IsInBasecamp() && !WaitForBaseTeleportDelay())
                {
                    return;
                }
            }

            logger.Debug("Starting next task step...");
            memory.Forget<BaseTeleportDelayMemory>();
            currentPathTask = pathStepExecutor.Execute(step);
            return;
        }

        if (!path.IsValid)
        {
            memory.Forget<GoalPathStepMemory>();
        }
    }

    private bool WaitForBaseTeleportDelay()
    {
        if (config.MaxBaseTeleportDelaySeconds <= 0)
        {
            return true;
        }

        if (!memory.TryRemember<BaseTeleportDelayMemory>(out BaseTeleportDelayMemory delay))
        {
            delay = new BaseTeleportDelayMemory(BaseTeleportDelay.Roll(config));
            if (delay.Delay <= TimeSpan.Zero)
            {
                return true;
            }

            memory.TryAdd(delay);
            logger.Debug("Waiting {Seconds:F1}s at camp before teleport", delay.Delay.TotalSeconds);
            return false;
        }

        return delay.IsReady();
    }

    private void BeginMountThenPause(string reason)
    {
        if (!mtr.GetMovement().UseMount || conditions[ConditionFlag.Mounted])
        {
            PauseForManualPathing(reason);
            return;
        }

        pendingPauseReason = reason;
        mountBeforePauseDeadline = DateTime.UtcNow + MountBeforePauseTimeout;
        if (!conditions[ConditionFlag.Mounting])
        {
            TryCastMount(mtr.GetMovement().MountId);
        }
    }

    private bool FinishMountBeforePause()
    {
        if (pendingPauseReason == null)
        {
            return false;
        }

        if (conditions[ConditionFlag.Mounted]
            || !mtr.GetMovement().UseMount
            || DateTime.UtcNow >= mountBeforePauseDeadline)
        {
            string reason = pendingPauseReason;
            pendingPauseReason = null;
            PauseForManualPathing(reason);
            return true;
        }

        if (!conditions[ConditionFlag.Mounting]
            && EzThrottler.Throttle("Pathfinding::MountBeforePause", 750))
        {
            TryCastMount(mtr.GetMovement().MountId);
        }

        return true;
    }

    private static string TeleportOnlyMessage(string where) =>
        $"Stop after Return: {where} — paused so you can walk the rest "
        + "(Illegal Mode → Stop after Return; toggle Illegal Mode to resume)";

    private void ReplanAfterPathCancel(string reason)
    {
        logger.Debug("{Reason} — dropping route for replan", reason);
        pathfinder.Stop();
        currentPathTask = null;
        pendingPauseReason = null;
        memory.Forget<GoalPathStepMemory>();
        memory.Forget<BaseTeleportDelayMemory>();
    }

    private void DropUnreachableGoal(string reason)
    {
        logger.Info("{Reason} — skipping this FATE/CE briefly so Illegal Mode can pick another", reason);
        pathfinder.Stop();
        ResetPathfinding();
        consecutiveRoutingFails = 0;
        failedRouteSteps = 0;

        if (memory.TryRemember<GoalMemory>(out GoalMemory goal))
        {
            memory.Forget<RouteUnreachableGoalMemory>();
            memory.TryAdd(new RouteUnreachableGoalMemory(goal.Goal, RouteUnreachableSkipTtl));
        }

        memory.Forget<GoalPathStepMemory>();
        memory.Forget<GoalMemory>();
        memory.Forget<BaseTeleportDelayMemory>();
    }

    private void PauseForManualPathing(string reason)
    {
        logger.Info("{Reason} (toggle Illegal Mode to resume)", reason);
        pathfinder.Stop();
        ResetPathfinding();
        consecutiveRoutingFails = 0;
        memory.Forget<GoalPathStepMemory>();
        memory.Forget<GoalMemory>();
        memory.Forget<BaseTeleportDelayMemory>();
        memory.TryAdd<NavigationInterruptedMemory>();
    }

    private void ResetPathfinding()
    {
        PathStepSoftStop.Cancel(manager);

        currentPathTask = null;
        pendingPauseReason = null;
        pathfinder.Stop();
    }

    private static unsafe void ClearHardAndSoftTarget()
    {
        TargetSystem* targets = TargetSystem.Instance();
        if (targets == null)
        {
            return;
        }

        targets->Target = null;
        targets->SoftTarget = null;
    }

    private static void TryCastMount(uint preferredMountId = 0)
    {
        ClearHardAndSoftTarget();

        Ocelot.Actions.Action mount = Actions.Mount(preferredMountId);
        if (mount.CanCast())
        {
            mount.Cast();
            return;
        }

        if (preferredMountId != 0 && Actions.MountRoulette.CanCast())
        {
            Actions.MountRoulette.Cast();
        }
    }
}
