using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Data.Zones;
using Ocelot.Chain;
using Ocelot.Chain.Extensions;
using Ocelot.Extensions;
using Ocelot.Chain.Middleware.Chain;
using Ocelot.Chain.Middleware.Step;
using Ocelot.Chain.Steps;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using System.Numerics;
using ECommonsPlayer = ECommons.GameHelpers.Player;

namespace BOCCHI.Common.Services.Paths;

public static class MappingTheRealmRoute
{
    private static readonly TimeSpan RouteTimeout = TimeSpan.FromMinutes(10);

    private const float FloorSnapExtents = 5f;

    private static readonly TimeSpan StartWait = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(2);

    public const float ShardFreeDistance = 250f;

    // MTR plans every shard both ways (~7 s) before a short trip it then walks anyway.
    public static MovementOptions? ForDistance(MovementOptions? options, float distance) =>
        distance < ShardFreeDistance
            ? (options ?? new MovementOptions()) with { UseAetherytes = false, UseAethernet = false, UseWarps = false }
            : options;

    private const float WidenStep = 3f;

    private const float ArrivalTolerance = 1.5f;

    // Return, the load and a shard hop take about as long as riding this far.
    private const float ReturnCost = 150f;

    // Returning without this check made a 608 y ride into a 1016 y trip (Eye to Eye from a North Horn CE).
    public static bool ShouldReturnFirst(Vector3 from, Vector3 goal, Vector3? camp, IEnumerable<Vector3>? shards = null) =>
        camp is { } at
        && from.Distance2D(goal) >= ShardFreeDistance
        && from.Distance2D(at) > NavigationConstants.CampRadius
        && (shards ?? []).Append(at).Min(hub => hub.Distance2D(goal)) + ReturnCost < from.Distance2D(goal);

    public static IEnumerable<Vector3> UnlockedShards(IZone zone) =>
        zone.GetAetherytes().Where(a => zone.IsUsableAethernetDestination(a.Id)).Select(a => a.Position);

    // Not PointOnFloor first: it can return ground far outside its box, and pot trips ended up to 11 y off.
    public static Vector3 AreaTarget(Vector3 destination, IVNavmeshIpc vnav, IPathfinder pathfinder) =>
        vnav.TryFindPointOnMesh(destination, FloorSnapExtents, FloorSnapExtents, out Vector3 nearest)
            ? nearest
            : pathfinder.SnapToMesh(destination, FloorSnapExtents);

    public static float AreaRadius(int attempt, float radius, float? widenTo) =>
        widenTo is { } cap && cap > radius ? MathF.Min(radius + (WidenStep * (attempt - 1)), cap) : radius;

    public static int Attempts(float radius, float? widenTo) =>
        widenTo is { } cap && cap > radius ? 1 + (int)MathF.Ceiling((cap - radius) / WidenStep) : 2;

    public static bool MayTryPartial(string reason, float radius, float? widenTo, uint? baseId) =>
        baseId == null
        && (widenTo == null || widenTo > radius)
        && (reason.Contains("Could not reach ground", StringComparison.Ordinal)
            || reason.Contains("No MappingTheRealm route", StringComparison.Ordinal));

    public static IChain Build(
        IChain chain,
        IMappingTheRealmIpc mtr,
        IPathfinder pathfinder,
        IVNavmeshIpc vnav,
        ILogger logger,
        uint territory,
        Vector3 destination,
        float radius,
        MovementOptions? options = null,
        uint? baseId = null,
        float? widenTo = null)
    {
        Task? route = null;
        Task<Vector3>? partial = null;
        Vector3 target = destination;
        string call = string.Empty;
        string? noRoute = null;
        int attempts = baseId != null ? 2 : Attempts(radius, widenTo);
        int attempt = 0;
        DateTime giveUpAt = DateTime.MaxValue;
        DateTime startBy = DateTime.MaxValue;
        DateTime busyBy = DateTime.MaxValue;
        return chain
            .UseMiddleware<LogChainMiddleware>()
            .UseMiddleware(new RetryChainMiddleware(logger)
            {
                DelayMs = 500,
                MaxAttempts = attempts + 1,
                ShouldRetryOnResult = _ => attempt < attempts || noRoute != null,
                ShouldRetryOnException = _ => attempt < attempts,
            })
            .UseStepMiddleware<RunOnMainThreadMiddleware>()
            .Then(_ =>
            {
                attempt++;
                // Stop our own last route first, or every new trip waits for it.
                mtr.Stop();
                startBy = DateTime.UtcNow + StartWait;
                busyBy = DateTime.UtcNow + BusyWait;
                return StepResult.Success();
            }, "Plan MappingTheRealm route")
            // MTR and vnavmesh handle one route at a time; one asked for while they are busy fails.
            .Then(new WaitUntilStep(_ => new ValueTask<bool>((vnav.IsNavmeshReady() && (!mtr.IsPathing() || DateTime.UtcNow > busyBy)) || DateTime.UtcNow > startBy), TimeSpan.MaxValue, name: "Wait for MappingTheRealm to be free"))
            .Then((_, token) =>
            {
                if (!mtr.IsAvailable)
                {
                    return new ValueTask<StepResult>(StepResult.Failure("MappingTheRealm is not loaded"));
                }

                if (baseId is { } objectId)
                {
                    call = "PathToInteractable";
                    route = mtr.PathToInteractable(territory, destination, objectId, radius, token,
                        ForDistance(options, ECommonsPlayer.Position.Distance2D(destination)));
                }
                else
                {
                    // Snap to the ground: the area check includes height, so a point in the air found no area.
                    target = AreaTarget(destination, vnav, pathfinder);
                    MovementOptions? request = ForDistance(options, ECommonsPlayer.Position.Distance2D(target));
                    float area = AreaRadius(attempt, radius, widenTo);
                    if (attempt > attempts)
                    {
                        logger.Warning("MappingTheRealm found no full route ({Reason}), trying PathToAllowPartial", noRoute ?? string.Empty);
                        call = "PathToAllowPartial";
                        route = partial = mtr.PathToAllowPartial(territory, target, token, request);
                    }
                    else if (area > 0f)
                    {
                        call = "PathToArea";
                        route = mtr.PathToArea(territory, target, area, true, token, request);
                    }
                    else
                    {
                        call = "PathTo";
                        route = mtr.PathTo(territory, target, token, request);
                    }
                }
                giveUpAt = DateTime.UtcNow + RouteTimeout;
                return new ValueTask<StepResult>(StepResult.Success());
            }, "Start MappingTheRealm route")
            // Must also end on a timeout, or the route keeps going after the chain gave up.
            .Then(new WaitUntilStep(_ => new ValueTask<bool>(route?.IsCompleted != false || DateTime.UtcNow > giveUpAt), TimeSpan.MaxValue, name: "Wait for MappingTheRealm route"))
            .Then(_ =>
            {
                string reason = route?.Exception?.GetBaseException().Message ?? "timed out";
                if (route is { IsCompletedSuccessfully: true })
                {
                    float left = partial is { IsCompletedSuccessfully: true } ? Vector3.Distance(partial.Result, target) : 0f;
                    if (left <= MathF.Max(AreaRadius(attempts, radius, widenTo), ArrivalTolerance))
                    {
                        return StepResult.Success();
                    }

                    reason = FormattableString.Invariant($"stopped {left:f1} yalms short");
                }

                mtr.Stop();
                string fullRoute = partial != null ? $" Full route: {noRoute}" : string.Empty;
                noRoute = mtr.HasPartialPaths && MayTryPartial(reason, radius, widenTo, baseId) ? reason : null;
                return StepResult.Failure($"MappingTheRealm could not finish the route ({call}): {reason}{fullRoute}");
            }, "MappingTheRealm route result");
    }
}
