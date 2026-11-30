using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.CriticalEncounters;
using BOCCHI.Common.Data.Fates;
using BOCCHI.Common.Data.Goals;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.Zones;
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
    IObjectTable objects,
    IZoneProvider zones,
    IFateRepository fates,
    IFateContext fateContext,
    AutomatorConfig config,
    IFramework framework,
    CriticalEncounterGeometry geometry,
    IVNavmeshIpc vnav,
    ILogger<PathCalculator> logger
) : IPathCalculator
{
    // Fixed for the session so replans keep the CE spot, but each player stands somewhere else.
    private static readonly int SessionSeed = Random.Shared.Next();

    public Task<PathCalculationResult> CalculateToPosition(Vector3 destination, float arrivalRange) =>
        Task.FromResult(CalculateToPositionCore(destination, arrivalRange));

    private PathCalculationResult CalculateToPositionCore(Vector3 destination, float arrivalRange)
    {
        if (objects.LocalPlayer is not { } player)
        {
            return PathCalculationResult.NoTravelNeeded();
        }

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

        List<PathStep> steps = Plan(from, destination, zone.GetStartingPosition(), preferReturn);

        logger.Debug(
            "Position path planned: {Count} step(s) toward {Pos:F0} ({Dist:F0}y)",
            steps.Count,
            destination,
            distance);

        return PathCalculationResult.Planned(steps);
    }

    public Task<PathCalculationResult> Calculate(IGoal goal)
    {
        try
        {
            return Task.FromResult(CalculateCore(goal));
        }
        catch (Exception ex)
        {
            logger.Error(ex, "Path calculation faulted for {Goal}", goal.GoalType);
            return Task.FromResult(PathCalculationResult.Failed());
        }
    }

    private PathCalculationResult CalculateCore(IGoal goal)
    {
        if (objects.LocalPlayer is not { } player)
        {
            return PathCalculationResult.NoTravelNeeded();
        }

        Vector3 from = player.Position;
        OccultCrescentHelper.SnapshotAethernetUnlocks();

        IZone zone = zones.GetZone();
        if (!zone.IsOccultCrescentZone())
        {
            return PathCalculationResult.NoTravelNeeded();
        }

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
        if (GetGoalPosition(goal, zone) is not { } goalPosition)
        {
            logger.Error("No zone data for {Goal}", goal.GoalType);
            return PathCalculationResult.Failed();
        }

        Vector3 pathGoal = goalPosition;
        Vector3? potPrepositionStandOff = null;
        if (goal.GoalType is FateGoal liveFateGoal
            && fates.Snapshot().FirstOrDefault(f => f.Id.Value == liveFateGoal.id.Value) is { } liveFate)
        {
            pathGoal = liveFate.Position;
        }
        else if (goal.GoalType is FateGoal potPreposition
                 && zone.IsPotFate(potPreposition.id.Value))
        {
            potPrepositionStandOff = NavigationApproach.GetPotPrepositionPosition(goalPosition, from);
        }

        float ceCombatRadius = 0f;
        ActivityAreaShape ceShape = ActivityAreaShape.Circle;
        Vector3? ceWaitCenter = null;
        float ceStandRadius = 0f;
        int ceId = 0;
        Vector3 ceStaging = pathGoal;
        if (goal.GoalType is CriticalEncounterGoal ceGoalForRadius)
        {
            ceId = ceGoalForRadius.id.Value;
            ActivityData? authoredCe = zone.GetCriticalEncounterData()
                .FirstOrDefault(a => a.Id == ceId);
            Vector3 authoredStaging = authoredCe?.Position ?? pathGoal;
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
                logger.Debug(
                    "CE {Id} path goal at authored {Pos:F0} ({Shape}, combat radius {Radius:F0}, wait centre {Center:F0}{Note})",
                    ceGoalForRadius.id.Value,
                    pathGoal,
                    ceShape,
                    ceCombatRadius,
                    ceWaitCenter.Value,
                    rejected || resolveDetail.StartsWith("alternate", StringComparison.Ordinal)
                        ? $", {resolveDetail}"
                        : "");
            }
        }

        Vector3 arrivalCheck = potPrepositionStandOff ?? pathGoal;
        float distanceToGoal = from.Distance2D(arrivalCheck);
        bool insideCeWait = ceCombatRadius > 0f && (
            (ceWaitCenter is { } waitCenter
             && NavigationConstants.IsInsideCriticalEncounterWaitArea(
                 waitCenter,
                 ceCombatRadius,
                 ceShape,
                 from))
            || NavigationConstants.IsInsideCriticalEncounterWaitArea(
                pathGoal,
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

        List<PathStep> resolvedSteps = Plan(
            from,
            pathGoal,
            zone.GetStartingPosition(),
            preferReturn,
            ceCombatRadius,
            ceShape,
            ceStandRadius);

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
                    waitAt, red, ceShape, ceStandRadius, stableSeed: HashCode.Combine(ceId, SessionSeed));
                if (TryResolveCriticalEncounterPathfindTarget(
                        approach,
                        waitAt,
                        pathGoal,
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
                    // Rewriting to an off-mesh wait centre replans forever (Eternal Watch sits under the platform).
                    logger.Debug(
                        "CE approach off-mesh at {Approach:F0} — keeping planned path toward {Goal:F0}",
                        approach,
                        pathGoal);
                }
            }
            catch (Exception ex)
            {
                // The vnav snap can throw mid-rewrite; keep the planned route instead of failing it.
                logger.Warning(
                    ex,
                    "CE approach rewrite failed — keeping planned path toward {Goal:F0}",
                    pathGoal);
            }
        }

        // MTR knows no ground near some FATE centres (A Delicate Balance), so every 5 y landing failed and the FATE was skipped.
        if (goal.GoalType is FateGoal && potPrepositionStandOff == null
            && resolvedSteps.FindLastIndex(step => step.PathStepData is Pathfind) is var last and >= 0
            && resolvedSteps[last].PathStepData is Pathfind travel)
        {
            resolvedSteps[last] = new PathStep
            {
                PathStepData = travel with { RetryRange = NavigationConstants.FateRetryArrivalRadius },
                Kind = PathStepKind.Pathfind,
            };
        }

        if (config.StopAfterReturn)
        {
            resolvedSteps = resolvedSteps
                .Where(step => step.Kind != PathStepKind.Pathfind)
                .ToList();
        }

        logger.Debug(
            "Path planned: {Count} step(s) toward {Pos:F0} ({Dist:F0}y)",
            resolvedSteps.Count,
            arrivalCheck,
            distanceToGoal);

        return PathCalculationResult.Planned(resolvedSteps);
    }

    private static Vector3? GetGoalPosition(IGoal goal, IZone zone) => goal.GoalType switch
    {
        CriticalEncounterGoal(var id) => zone.GetCriticalEncounterData().FirstOrDefault(a => a.Id == id.Value)?.Position,
        FateGoal(var id) => zone.GetNormalFateData().Concat(zone.GetPotFateData()).FirstOrDefault(a => a.Id == id.Value)?.Position,
        ForkedTowerGoal => zone.ForkedTowerEntrance,
        var _ => null
    };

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

    // Action state is only safe to read on the framework thread.
    private bool IsReturnPreferredNow() =>
        (config.PreferReturnOverShardWalk || config.StopAfterReturn) && framework.IsInFrameworkUpdateThread && OccultReturn.CanCast();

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

    // From camp MTR warps through the camp aetheryte, so Return pays off on any trip long enough for MTR to use shards.
    public static bool ShouldReturnFirst(Vector3 from, Vector3 goal, Vector3? camp, bool preferReturn) =>
        preferReturn
        && camp is { } at
        && from.Distance2D(goal) >= MappingTheRealmRoute.ShardFreeDistance
        && from.Distance2D(at) > NavigationConstants.CampRadius;

    public static List<PathStep> Plan(
        Vector3 from,
        Vector3 goal,
        Vector3 camp,
        bool preferReturn,
        float ceCombatRadius = 0f,
        ActivityAreaShape ceShape = ActivityAreaShape.Circle,
        float ceStandRadius = 0f)
    {
        bool returnFirst = ShouldReturnFirst(from, goal, camp, preferReturn);
        PathStep travel = PathStep.Pathfind(
            NavigationApproach.ResolveActivityApproach(goal, returnFirst ? camp : from, ceCombatRadius, ceShape, ceStandRadius),
            NavigationConstants.EventArrivalRadius);
        return returnFirst ? [PathStep.Return(), travel] : [travel];
    }
}
