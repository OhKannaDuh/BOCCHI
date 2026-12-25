using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Data.Zones;
using Ocelot.Chain;
using Ocelot.Chain.Extensions;
using Ocelot.Extensions;
using Ocelot.Chain.Middleware.Chain;
using Ocelot.Chain.Middleware.Step;
using Ocelot.Chain.Steps;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Services.Logger;
using System.Numerics;
using ECommonsPlayer = ECommons.GameHelpers.Player;

namespace BOCCHI.Common.Services.Paths;

public static class MappingTheRealmRoute
{
    private static readonly TimeSpan RouteTimeout = TimeSpan.FromMinutes(10);

    private const float FloorSnapExtents = 5f;

    private static readonly TimeSpan StartWait = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan FailurePause = TimeSpan.FromMilliseconds(500);

    private const float ReturnMinDistance = 250f;

    private const float ArrivalTolerance = 1.5f;

    private const float ReturnCost = 150f;

    // Returning without this check made a 608 y ride into a 1016 y trip (Eye to Eye from a North Horn CE).
    public static bool ShouldReturnFirst(Vector3 from, Vector3 goal, Vector3? camp, IEnumerable<Vector3>? shards = null) =>
        camp is { } at
        && from.Distance2D(goal) >= ReturnMinDistance
        && from.Distance2D(at) > NavigationConstants.CampRadius
        && (shards ?? []).Append(at).Min(hub => hub.Distance2D(goal)) + ReturnCost < from.Distance2D(goal);

    public static IEnumerable<Vector3> UnlockedShards(IZone zone) =>
        zone.GetAetherytes().Where(a => zone.IsUsableAethernetDestination(a.Id)).Select(a => a.Position);

    public static Vector3 AreaTarget(Vector3 destination, IMappingTheRealmIpc mtr) =>
        mtr.GetNearestPointOnMesh(destination, FloorSnapExtents, FloorSnapExtents)
        ?? mtr.GetFloor(destination, FloorSnapExtents)
        ?? destination;

    public static bool MayTryPartial(string reason, float radius, float? partialWithin, uint? baseId) =>
        baseId == null
        && (partialWithin == null || partialWithin > radius)
        && (reason.Contains("Could not reach ground", StringComparison.Ordinal)
            || reason.Contains("No MappingTheRealm route", StringComparison.Ordinal)
            || reason.Contains("No alternative route was found", StringComparison.Ordinal));

    public static IChain Build(
        IChain chain,
        IMappingTheRealmIpc mtr,
        ILogger logger,
        uint territory,
        Vector3 destination,
        float radius,
        MovementOptions? options = null,
        uint? baseId = null,
        float? partialWithin = null)
    {
        Task? route = null;
        Vector3 target = destination;
        string call = string.Empty;
        string? noRoute = null;
        bool partial = false;
        bool busy = false;
        int attempt = 0;
        DateTime giveUpAt = DateTime.MaxValue;
        DateTime startBy = DateTime.MaxValue;
        DateTime busyBy = DateTime.MaxValue;
        // Without this, a trip still running when you leave the Crescent travels back into it.
        options = (options ?? new MovementOptions()) with { StayInZone = true };
        return chain
            .UseMiddleware<LogChainMiddleware>()
            .UseMiddleware(new RetryChainMiddleware(logger)
            {
                MaxAttempts = 3,
                ShouldRetryOnResult = _ => !partial && (noRoute != null || (busy && attempt == 1)),
                ShouldRetryOnException = _ => false,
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
            // MTR handles one route at a time; one asked for while it is busy fails.
            .Then(new WaitUntilStep(_ => new ValueTask<bool>((mtr.IsMeshReady() && ((!mtr.IsPathing() && !mtr.IsMoving()) || DateTime.UtcNow > busyBy)) || DateTime.UtcNow > startBy), TimeSpan.MaxValue, name: "Wait for MappingTheRealm to be free"))
            .Then((_, token) =>
            {
                if (!mtr.IsAvailable)
                {
                    return new ValueTask<StepResult>(StepResult.Failure("MappingTheRealm is not loaded"));
                }

                if (baseId is { } objectId)
                {
                    call = "PathToInteractable";
                    route = mtr.PathToInteractable(territory, destination, objectId, radius, token, options);
                }
                else
                {
                    // Snap to the ground: the area check includes height, so a point in the air found no area.
                    target = AreaTarget(destination, mtr);
                    if (noRoute != null)
                    {
                        logger.Warning("MappingTheRealm found no full route ({Reason}), trying PathToAllowPartial", noRoute);
                        partial = true;
                        call = "PathToAllowPartial";
                        route = mtr.PathToAllowPartial(territory, target, token, options);
                    }
                    else if (radius > 0f)
                    {
                        call = "PathToArea";
                        route = mtr.PathToArea(territory, target, radius, true, token, options);
                    }
                    else
                    {
                        call = "PathTo";
                        route = mtr.PathTo(territory, target, token, options);
                    }
                }
                giveUpAt = DateTime.UtcNow + RouteTimeout;
                return new ValueTask<StepResult>(StepResult.Success());
            }, "Start MappingTheRealm route")
            // Must also end on a timeout, or the route keeps going after the chain gave up.
            .Then(new WaitUntilStep(_ => new ValueTask<bool>(route?.IsCompleted != false || DateTime.UtcNow > giveUpAt), TimeSpan.MaxValue, name: "Wait for MappingTheRealm route"))
            .Then(async (_, token) =>
            {
                if (route is { IsCanceled: true })
                {
                    return StepResult.Canceled();
                }

                string reason = route?.Exception?.GetBaseException().Message ?? "timed out";
                if (partial)
                {
                    // MTR also reports a failure when you already stand as close as it can get.
                    float left = Vector3.Distance(ECommonsPlayer.Position, target);
                    if (left <= MathF.Max(partialWithin ?? radius, ArrivalTolerance))
                    {
                        return StepResult.Success();
                    }

                    if (route is { IsCompletedSuccessfully: true })
                    {
                        reason = FormattableString.Invariant($"stopped {left:f1} yalms short");
                    }

                    reason = $"{reason} Full route: {noRoute}";
                }
                else if (route is { IsCompletedSuccessfully: true })
                {
                    return StepResult.Success();
                }

                mtr.Stop();
                busy = reason.Contains("already executing a route", StringComparison.Ordinal)
                    || reason.Contains("Local movement is active", StringComparison.Ordinal);
                if (!partial)
                {
                    noRoute = MayTryPartial(reason, radius, partialWithin, baseId) ? reason : null;
                }

                // Pots, hunts and buffs ask again at once; without this pause a failing trip floods MTR every frame.
                await Task.Delay(FailurePause, token);
                return StepResult.Failure($"MappingTheRealm could not finish the route ({call}): {reason}");
            }, "MappingTheRealm route result");
    }
}
