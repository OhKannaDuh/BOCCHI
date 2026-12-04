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

    private const float FloorColumn = 1f;

    private const float FloorLift = 1f;

    private static readonly TimeSpan StartWait = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(2);

    public const float ShardFreeDistance = 250f;

    // MTR plans every shard both ways (~7 s) before a short trip it then walks anyway.
    public static MovementOptions? ForDistance(MovementOptions? options, float distance) =>
        distance < ShardFreeDistance
            ? (options ?? new MovementOptions()) with { UseAetherytes = false, UseAethernet = false, UseWarps = false }
            : options;

    private const float WidenStep = 3f;

    // From camp MTR warps through the camp aetheryte, so Return pays off on any trip long enough for MTR to use shards.
    public static bool ShouldReturnFirst(Vector3 from, Vector3 goal, Vector3? camp) =>
        camp is { } at
        && from.Distance2D(goal) >= ShardFreeDistance
        && from.Distance2D(at) > NavigationConstants.CampRadius;

    // The floor lookup skips ground above the point, and the mesh sits a little above real ground: the 5y box then picked other ground sideways.
    public static Vector3 AreaTarget(Vector3 destination, IVNavmeshIpc vnav, IPathfinder pathfinder) =>
        vnav.TryFindPointOnFloor(destination with { Y = destination.Y + FloorLift }, FloorColumn, out Vector3 below)
            ? below
            : pathfinder.SnapToMesh(destination, FloorSnapExtents);

    public static float AreaRadius(int attempt, float radius, float? widenTo) =>
        widenTo is { } cap && cap > radius ? MathF.Min(radius + (WidenStep * (attempt - 1)), cap) : radius;

    public static int Attempts(float radius, float? widenTo) =>
        widenTo is { } cap && cap > radius ? 1 + (int)MathF.Ceiling((cap - radius) / WidenStep) : 2;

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
        int attempt = 0;
        DateTime giveUpAt = DateTime.MaxValue;
        DateTime startBy = DateTime.MaxValue;
        DateTime busyBy = DateTime.MaxValue;
        return chain
            .UseMiddleware<LogChainMiddleware>()
            .UseMiddleware(new RetryChainMiddleware(logger)
            {
                DelayMs = 500,
                MaxAttempts = baseId != null ? 2 : Attempts(radius, widenTo),
            })
            .UseStepMiddleware<RunOnMainThreadMiddleware>()
            .Then(_ =>
            {
                // Our own previous route can still count as pathing; waiting it out stalls every new leg.
                mtr.Stop();
                startBy = DateTime.UtcNow + StartWait;
                busyBy = DateTime.UtcNow + BusyWait;
                return StepResult.Success();
            }, "Plan MappingTheRealm route")
            // MTR runs one route at a time on vnav's mesh; a route asked for while either is busy fails.
            .Then(new WaitUntilStep(_ => new ValueTask<bool>((vnav.IsNavmeshReady() && (!mtr.IsPathing() || DateTime.UtcNow > busyBy)) || DateTime.UtcNow > startBy), TimeSpan.MaxValue, name: "Wait for MappingTheRealm to be free"))
            .Then((_, token) =>
            {
                if (!mtr.IsAvailable)
                {
                    return new ValueTask<StepResult>(StepResult.Failure("MappingTheRealm is not loaded"));
                }

                if (baseId is { } objectId)
                {
                    route = mtr.PathToInteractable(territory, destination, objectId, radius, token,
                        ForDistance(options, ECommonsPlayer.Position.Distance2D(destination)));
                }
                else
                {
                    // The area check includes height, so an authored point floating above the ground found no area.
                    Vector3 target = AreaTarget(destination, vnav, pathfinder);
                    MovementOptions? request = ForDistance(options, ECommonsPlayer.Position.Distance2D(target));
                    float area = AreaRadius(++attempt, radius, widenTo);
                    route = area > 0f
                        ? mtr.PathToArea(territory, target, area, true, token, request)
                        : mtr.PathTo(territory, target, token, request);
                }
                giveUpAt = DateTime.UtcNow + RouteTimeout;
                return new ValueTask<StepResult>(StepResult.Success());
            }, "Start MappingTheRealm route")
            // The result step must run on a timeout too, or the route keeps going after the chain gave up.
            .Then(new WaitUntilStep(_ => new ValueTask<bool>(route?.IsCompleted != false || DateTime.UtcNow > giveUpAt), TimeSpan.MaxValue, name: "Wait for MappingTheRealm route"))
            .Then(_ =>
            {
                if (route is { IsCompletedSuccessfully: true })
                {
                    return StepResult.Success();
                }

                mtr.Stop();
                return StepResult.Failure($"MappingTheRealm could not finish the route: {route?.Exception?.GetBaseException().Message ?? "timed out"}");
            }, "MappingTheRealm route result");
    }
}
