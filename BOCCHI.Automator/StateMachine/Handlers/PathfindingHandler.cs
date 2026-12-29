using BOCCHI.Automator.Data;
using BOCCHI.Automator.Services;
using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Services;
using BOCCHI.Common.Services.Paths;
using Dalamud.Plugin.Services;
using Ocelot.Chain;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.Translation;
using Ocelot.States.Score;
using Ocelot.Windows;

namespace BOCCHI.Automator.StateMachine.Handlers;

public class PathfindingHandler
(
    IAutomatorMemory memory,
    IPathStepExecutor pathStepExecutor,
    IChainManager manager,
    IObjectTable objects,
    IPathfinder pathfinder,
    ITargetManager targetManager,
    UIConfig uiConfig,
    IChatGui chat,
    ITranslator<MainWindow> translator,
    AutoRotationController autoRotation,
    ILogger<PathfindingHandler> logger
) : ScoreStateHandler<AutomatorState, StatePriority>(AutomatorState.Pathfinding)
{
    private static readonly TimeSpan RouteUnreachableSkipTtl = TimeSpan.FromSeconds(90);

    private const int MaxRoutingRetries = 3;

    private Task<ChainResult>? currentPathTask;

    private int consecutiveRoutingFails;

    private const int MaxFailedRouteSteps = 2;

    // A failed route is planned again, so without this count an unreachable goal is tried forever.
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
        if (objects.LocalPlayer is null)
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
                memory.Forget<GoalPathStepMemory>();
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

        if (currentPathTask != null)
        {
            if (currentPathTask.IsCompleted)
            {
                if (currentPathTask.Status == TaskStatus.RanToCompletion)
                {
                    ChainResult result = currentPathTask.Result;
                    if (result.IsSuccess)
                    {
                        failedRouteSteps = 0;
                        path.DequeuePathStep();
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
            if (step.PathStepData is Pathfind)
            {
                // A route started while Return is still casting begins from the old place.
                if (memory.TryRemember<ReturningStateMemory>(out ReturningStateMemory _))
                {
                    return;
                }
            }

            currentPathTask = pathStepExecutor.Execute(step);
            return;
        }

        if (!path.IsValid)
        {
            memory.Forget<GoalPathStepMemory>();
        }
    }

    private void ReplanAfterPathCancel(string reason)
    {
        logger.Debug("{Reason} — dropping route for replan", reason);
        pathfinder.Stop();
        currentPathTask = null;
        memory.Forget<GoalPathStepMemory>();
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
    }

    private void ResetPathfinding()
    {
        PathStepSoftStop.Cancel(manager);

        currentPathTask = null;
        pathfinder.Stop();
    }
}
