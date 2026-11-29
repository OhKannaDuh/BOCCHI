using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.CriticalEncounters;
using BOCCHI.Common.Data.Fates;
using BOCCHI.Common.Data.Goals;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Data.Zones.Graph;
using BOCCHI.Common.Data.Zones.Graph.Traversal;
using BOCCHI.Common.Services;
using BOCCHI.Common.Services.Paths;
using BOCCHI.Treasure.Services;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using Ocelot.Extensions;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using System.Numerics;

namespace BOCCHI.Automator.Services.Paths;

public class PathCalculator
(
    IPathfinder pathfinder,
    IObjectTable objects,
    IZoneProvider zones,
    IFateRepository fates,
    IFateContext fateContext,
    AutomatorConfig config,
    MovementConfig movement,
    IFramework framework,
    CriticalEncounterGeometry geometry,
    IVNavmeshIpc vnav,
    ILogger<PathCalculator> logger
) : IPathCalculator
{
    public Task<PathCalculationResult> Calculate(IGoal goal) => Calculate(goal, allowAutoRebuild: true);

    public async Task<PathCalculationResult> CalculateToPosition(Vector3 destination, float arrivalRange)
    {
        if (objects.LocalPlayer is not { } player)
        {
            return PathCalculationResult.NoTravelNeeded();
        }

        // After an await this may run off the framework thread, where the player object must not be read.
        Vector3 from = player.Position;
        OccultCrescentHelper.SnapshotAethernetUnlocks();

        IZone zone = zones.GetZone();
        if (!zone.IsOccultCrescentZone())
        {
            return PathCalculationResult.NoTravelNeeded();
        }

        bool preferReturn = IsReturnPreferredNow();
        float distance = from.Distance2D(destination);
        if (distance <= arrivalRange)
        {
            return PathCalculationResult.NoTravelNeeded();
        }

        ZoneGraph graph = await zone.GetGraph();

        Node goalNode = new()
        {
            Type = NodeType.PotChest,
            Position = destination,
        };

        List<PathStep> steps = await FindResolvedPathSteps(
            graph,
            zone,
            from,
            goalNode,
            distance > NavigationConstants.MaxDirectWalkDistance,
            preferReturn);

        if (steps.Count == 0)
        {
            logger.Debug("No route to {Pos:F0} ({Dist:F0}y) — caller falls back to walking", destination, distance);
            return PathCalculationResult.Failed();
        }

        logger.Debug(
            "Position path planned: {Count} step(s) toward {Pos:F0} ({Dist:F0}y)",
            steps.Count,
            destination,
            distance);

        return PathCalculationResult.Planned(steps);
    }

    private async Task<PathCalculationResult> Calculate(IGoal goal, bool allowAutoRebuild)
    {
        try
        {
            return await CalculateCore(goal, allowAutoRebuild);
        }
        catch (Exception ex)
        {
            logger.Error(ex, "Path calculation faulted for {Goal}", goal.GoalType);
            return PathCalculationResult.Failed();
        }
    }

    private async Task<PathCalculationResult> CalculateCore(IGoal goal, bool allowAutoRebuild)
    {
        if (objects.LocalPlayer is not { } player)
        {
            logger.Debug("Path for {Goal}: no player", goal.GoalType);
            return PathCalculationResult.NoTravelNeeded();
        }

        // After an await this may run off the framework thread, where the player object must not be read.
        Vector3 from = player.Position;
        OccultCrescentHelper.SnapshotAethernetUnlocks();

        IZone zone = zones.GetZone();
        if (!zone.IsOccultCrescentZone())
        {
            logger.Debug("Path for {Goal}: not in Occult Crescent", goal.GoalType);
            return PathCalculationResult.NoTravelNeeded();
        }

        // The CE area reads game memory and shared caches, so resolve it here, before the first await.
        CriticalEncounterArea? resolvedCeArea = null;
        string resolvedCeDetail = "";
        if (goal.GoalType is CriticalEncounterGoal ceGoalEarly
            && zone.GetCriticalEncounterData().FirstOrDefault(a => a.Id == ceGoalEarly.id.Value) is { } authoredEarly)
        {
            resolvedCeArea = geometry.TryResolveForAuthored(ceGoalEarly.id.Value, authoredEarly.Position, out resolvedCeDetail);
        }

        if (goal.GoalType is FateGoal fateGoal
            && fateContext.GetFateId() == fateGoal.id
            && (!config.CombatAutorotation.UsesCombatAutomation()
                || fateContext.IsInCombatWith(fateGoal.id)
                || IsWithinFateAiHandoff(from, fateGoal.id)))
        {
            logger.Debug("Already inside target FATE.");
            return PathCalculationResult.NoTravelNeeded();
        }

        bool preferReturn = IsReturnPreferredNow();
        ZoneGraph graph = await zone.GetGraph();

        Node goalNode;
        try
        {
            goalNode = GetGoalNode(goal, graph);
        }
        catch (Exception ex)
        {
            logger.Error(ex, "Failed to resolve goal node");
            return await AutoRebuildAndRetry(zone, goal, allowAutoRebuild, "missing activity node");
        }

        Node pathGoal = goalNode;
        Vector3? potPrepositionStandOff = null;
        if (goal.GoalType is FateGoal liveFateGoal
            && fates.Snapshot().FirstOrDefault(f => f.Id.Value == liveFateGoal.id.Value) is { } liveFate)
        {
            pathGoal = new Node
            {
                Id = goalNode.Id,
                Type = goalNode.Type,
                Position = liveFate.Position,
                Metadata = goalNode.Metadata
            };
        }
        else if (goal.GoalType is FateGoal potPreposition
                 && zone.IsPotFate(potPreposition.id.Value))
        {
            potPrepositionStandOff = NavigationApproach.GetPotPrepositionPosition(goalNode.Position, from);
        }

        float ceCombatRadius = 0f;
        ActivityAreaShape ceShape = ActivityAreaShape.Circle;
        Vector3? ceWaitCenter = null;
        float ceStandRadius = 0f;
        int ceId = 0;
        Vector3 ceStaging = pathGoal.Position;
        if (goal.GoalType is CriticalEncounterGoal ceGoalForRadius)
        {
            ceId = ceGoalForRadius.id.Value;
            ActivityData? authoredCe = zone.GetCriticalEncounterData()
                .FirstOrDefault(a => a.Id == ceId);
            Vector3 authoredStaging = authoredCe?.Position ?? pathGoal.Position;
            ceStaging = authoredStaging;
            string resolveDetail = resolvedCeDetail;
            if (authoredCe == null)
            {
                resolvedCeArea = geometry.TryResolveForAuthored(ceGoalForRadius.id.Value, authoredStaging, out resolveDetail);
            }

            if (resolvedCeArea is { Radius: > 0 } area)
            {
                ceShape = NavigationConstants.ResolveCriticalEncounterShape(
                    zone,
                    ceGoalForRadius.id.Value,
                    area.IsSquare);
                ceStandRadius = authoredCe?.StandRadius ?? 0f;
                CriticalEncounter.SanitizeRegistration(
                    authoredStaging,
                    area.Center,
                    area.Radius,
                    out Vector3 sanitizedCenter,
                    out float sizeOk,
                    out bool rejected,
                    authoredCe?.CombatRadius);
                ceWaitCenter = sanitizedCenter;
                ceCombatRadius = sizeOk;
                zone.ApplyCriticalEncounterCombat(ceGoalForRadius.id.Value, ceCombatRadius, ceShape);
                logger.Debug(
                    "CE {Id} path goal at authored {Pos:F0} ({Shape}, combat radius {Radius:F0}, wait centre {Center:F0}{Note})",
                    ceGoalForRadius.id.Value,
                    pathGoal.Position,
                    ceShape,
                    ceCombatRadius,
                    ceWaitCenter.Value,
                    rejected || resolveDetail.StartsWith("alternate", StringComparison.Ordinal)
                        ? $", {resolveDetail}"
                        : "");
            }
        }

        Vector3 arrivalCheck = potPrepositionStandOff ?? pathGoal.Position;
        float distanceToGoal = from.Distance2D(arrivalCheck);
        bool insideCeWait = ceCombatRadius > 0f && (
            (ceWaitCenter is { } waitCenter
             && NavigationConstants.IsInsideCriticalEncounterWaitArea(
                 waitCenter,
                 ceCombatRadius,
                 ceShape,
                 from))
            || NavigationConstants.IsInsideCriticalEncounterWaitArea(
                pathGoal.Position,
                ceCombatRadius,
                ceShape,
                from));

        if (insideCeWait)
        {
            logger.Debug("Inside CE wait area at {Pos:F0} — no travel steps", arrivalCheck);
            return PathCalculationResult.NoTravelNeeded();
        }

        if (ceCombatRadius <= 0f && distanceToGoal <= NavigationConstants.EventArrivalRadius)
        {
            logger.Debug("Too close to destination ({Dist:F1}y).", distanceToGoal);
            return PathCalculationResult.NoTravelNeeded();
        }

        List<PathStep> resolvedSteps = await FindResolvedPathSteps(
            graph,
            zone,
            from,
            pathGoal,
            !insideCeWait && distanceToGoal > NavigationConstants.MaxDirectWalkDistance,
            preferReturn);

        if (potPrepositionStandOff is { } standOff)
        {
            RewriteLastPathfind(resolvedSteps, standOff);
        }
        else if (ceCombatRadius > 0f && ceWaitCenter is { } waitAt)
        {
            try
            {
                float red = NavigationConstants.CriticalEncounterRedRadius(
                    NavigationConstants.CriticalEncounterPaddedRadius(ceCombatRadius, ceShape),
                    ceShape);
                Vector3 approach = NavigationApproach.GetCriticalEncounterApproachPosition(
                    waitAt, red, ceShape, ceStandRadius, stableSeed: ceId);
                if (TryResolveCriticalEncounterPathfindTarget(
                        approach,
                        waitAt,
                        pathGoal.Position,
                        from,
                        out Vector3 pathTarget))
                {
                    if (CriticalEncounterPathOverrides.TryGetApproachVias(
                            zone.ZoneId,
                            ceId,
                            from,
                            ceStaging,
                            out IReadOnlyList<Vector3> vias))
                    {
                        InsertPathfindBeforeLast(resolvedSteps, vias, NavigationConstants.EventArrivalRadius);
                    }

                    RewriteLastPathfind(resolvedSteps, pathTarget);
                }
                else
                {
                    // Keep DirectWalk's last target — rewriting to an off-mesh wait centre
                    // cancel/replans forever (Eternal Watch Y~1.22 under the platform).
                    logger.Debug(
                        "CE approach off-mesh at {Approach:F0} — keeping planned path toward {Goal:F0}",
                        approach,
                        pathGoal.Position);
                }
            }
            catch (Exception ex)
            {
                // vnav snap IPC can fault mid-rewrite; keep the graph plan so we do not
                // surface RoutingFailed after calculators already found a cost.
                logger.Warning(
                    ex,
                    "CE approach rewrite failed — keeping planned path toward {Goal:F0}",
                    pathGoal.Position);
            }
        }

        int stepsBeforeTeleportOnlyStrip = resolvedSteps.Count;
        if (config.StopAfterReturn)
        {
            resolvedSteps = resolvedSteps
                .Where(step => step.Kind != PathStepKind.Pathfind)
                .ToList();
            logger.Debug("TeleportOnlyTravel: {Count} step(s) after dropping pathfinds", resolvedSteps.Count);
        }

        if (resolvedSteps.Count == 0)
        {
            if (config.StopAfterReturn && stepsBeforeTeleportOnlyStrip > 0)
            {
                logger.Debug(
                    "Path planned: 0 step(s) toward {Pos:F0} ({Dist:F0}y) after teleport-only strip",
                    arrivalCheck,
                    distanceToGoal);
                return PathCalculationResult.Planned([]);
            }

            logger.Error(
                "No route to {Pos:F0} ({Dist:F0}y) — zone path map may be incomplete",
                arrivalCheck,
                distanceToGoal);
            return await AutoRebuildAndRetry(zone, goal, allowAutoRebuild, "no route to activity");
        }

        logger.Debug(
            "Path planned: {Count} step(s) toward {Pos:F0} ({Dist:F0}y)",
            resolvedSteps.Count,
            arrivalCheck,
            distanceToGoal);

        return PathCalculationResult.Planned(resolvedSteps);
    }

    private async Task<PathCalculationResult> AutoRebuildAndRetry(
        IZone zone,
        IGoal goal,
        bool allowAutoRebuild,
        string reason)
    {
        if (!allowAutoRebuild)
        {
            return PathCalculationResult.Failed();
        }

        logger.Warning("Auto-rebuilding zone path map ({Reason}) and retrying once", reason);
        zone.InvalidateGraph(reason);
        await zone.GetGraph();
        return await Calculate(goal, allowAutoRebuild: false);
    }

    private Node GetGoalNode(IGoal goal, ZoneGraph graph)
    {
        return goal.GoalType switch
        {
            CriticalEncounterGoal(var id) => GetActivityNode(id.Value, graph, NodeType.CriticalEncounter),
            FateGoal(var id) => GetActivityNode(id.Value, graph, NodeType.NormalFate, NodeType.PotFate),
            ForkedTowerGoal => GetForkedTowerNode(),
            var _ => throw new ArgumentOutOfRangeException()
        };
    }

    // The tower pad is not an authored activity, so it has no graph node — route to it like any position.
    private Node GetForkedTowerNode()
    {
        if (zones.GetZone().ForkedTowerEntrance is not { } entrance)
        {
            throw new InvalidOperationException("Zone has no Forked Tower entrance");
        }

        return new Node
        {
            Type = NodeType.CriticalEncounter,
            Position = entrance,
        };
    }

    private Node GetActivityNode(int id, ZoneGraph graph, params NodeType[] types)
    {
        List<Node> nodes = graph.GetNodesByTypes(types).Where(n =>
        {
            if (n.Metadata is not ActivityNodeMetadata meta)
            {
                return false;
            }

            return meta.Id == id;
        }).ToList();

        return nodes.Count == 0 ? throw new InvalidOperationException("No nodes for Activity") : nodes.First();
    }

    private bool IsWithinFateAiHandoff(Vector3 player, FateId id)
    {
        float nearest = float.MaxValue;
        foreach (IBattleNpc target in fateContext.GetTargets())
        {
            nearest = MathF.Min(nearest, player.Distance2D(target.Position) - target.HitboxRadius);
        }

        Fate? live = fates.Snapshot().FirstOrDefault(f => f.Id.Value == id.Value);
        float toCenter = live != null ? player.Distance2D(live.Position) : float.MaxValue;
        return NavigationConstants.IsWithinFateAiHandoff(toCenter, nearest);
    }

    // Action state is only safe to read on the framework thread; a retry after an await may not be on it.
    private bool IsReturnPreferredNow() =>
        movement.PreferReturnOverShardWalk && framework.IsInFrameworkUpdateThread && OccultReturn.CanCast();

    private async Task<List<PathStep>> FindResolvedPathSteps(
        ZoneGraph graph,
        IZone zone,
        Vector3 from,
        Node goal,
        bool addReturnCalculator,
        bool preferReturn)
    {
        // At camp or a shard there is no Return route; dropping the shard route then left only a walk from camp.
        preferReturn = preferReturn && await new ReturnTeleportWalkCalculator().CalculateAsync(graph, from, goal, pathfinder) != null;

        GraphTraverser traverser = new(graph, pathfinder, logger);
        foreach (IGraphCandidateCalculator calculator in RouteOptions.Calculators(addReturnCalculator, preferReturn))
        {
            traverser.AddCalculator(calculator);
        }

        List<PathStep> steps = await traverser.FindPath(from, goal);
        return steps
            .Select(step => AethernetNavigation.ResolveAetherytePathStep(step, zone, from))
            .ToList();
    }

    private bool TryResolveCriticalEncounterPathfindTarget(
        Vector3 approach,
        Vector3 waitCenter,
        Vector3 pathGoal,
        Vector3 player,
        out Vector3 pathTarget)
    {
        if (TreasurePathing.TrySnapToNavmesh(approach, player.Y, vnav, out pathTarget))
        {
            return true;
        }

        if (TreasurePathing.TrySnapToNavmesh(waitCenter, player.Y, vnav, out pathTarget))
        {
            logger.Debug(
                "CE approach off-mesh at {Approach:F0} — using snapped wait centre {Center:F0}",
                approach,
                pathTarget);
            return true;
        }

        if (TreasurePathing.TrySnapToNavmesh(pathGoal, player.Y, vnav, out pathTarget))
        {
            logger.Debug(
                "CE approach off-mesh at {Approach:F0} — using snapped path goal {Goal:F0}",
                approach,
                pathTarget);
            return true;
        }

        pathTarget = default;
        return false;
    }

    private static void InsertPathfindBeforeLast(List<PathStep> steps, IReadOnlyList<Vector3> vias, float range)
    {
        int lastPathfind = steps.FindLastIndex(step => step.PathStepData is Pathfind);
        if (lastPathfind < 0)
        {
            return;
        }

        foreach (Vector3 via in vias)
        {
            steps.Insert(lastPathfind, PathStep.Pathfind(via, range));
        }
    }

    private static void RewriteLastPathfind(List<PathStep> steps, Vector3 destination)
    {
        int lastPathfind = steps.FindLastIndex(step => step.PathStepData is Pathfind);
        if (lastPathfind < 0)
        {
            return;
        }

        float range = steps[lastPathfind].PathStepData is Pathfind(_, var r) ? r : 0f;
        steps[lastPathfind] = PathStep.Pathfind(destination, range);
    }
}
