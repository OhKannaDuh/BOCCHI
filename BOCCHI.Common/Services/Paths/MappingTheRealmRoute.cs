using BOCCHI.Common.Data.Aethernet;
using Ocelot.Chain;
using Ocelot.Chain.Extensions;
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

    private static readonly TimeSpan FailurePause = TimeSpan.FromMilliseconds(500);

    // Longer than MTR needs to pick a shard, or this closes the window MTR is still using.
    private static readonly TimeSpan WindowLeftOpenAfter = TimeSpan.FromSeconds(3);

    private const float ArrivalTolerance = 1.5f;

    // StayInZone: without it, a trip still running when you leave the Crescent travels back into it.
    public static MovementOptions ForCrescent(MovementOptions? asked) =>
        (asked ?? new MovementOptions()) with { StayInZone = true, QueueIfBusy = true, UseAetherytes = asked?.UseAetherytes ?? true };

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

    public static bool IsWindowLeftOpen(bool open, DateTime now, ref DateTime? openSince)
    {
        openSince = open ? openSince ?? now : null;
        return now - openSince >= WindowLeftOpenAfter;
    }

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
        DateTime giveUpAt = DateTime.MaxValue;
        DateTime startBy = DateTime.MaxValue;
        DateTime? windowOpenSince = null;
        options = ForCrescent(options);
        bool mayReturn = options.UseAetherytes == true;
        return chain
            .UseMiddleware<LogChainMiddleware>()
            .UseMiddleware(new RetryChainMiddleware(logger)
            {
                MaxAttempts = 3,
                ShouldRetryOnResult = _ => !partial && noRoute != null,
                ShouldRetryOnException = _ => false,
            })
            .UseStepMiddleware<RunOnMainThreadMiddleware>()
            .Then(_ =>
            {
                // Stop our own last route first, or every new trip waits for it.
                mtr.Stop();
                startBy = DateTime.UtcNow + StartWait;
                return StepResult.Success();
            }, "Plan MappingTheRealm route")
            // The last attack blocks Return for a moment, and MTR then plans the whole trip without it.
            .Then(new WaitUntilStep(_ => new ValueTask<bool>((mtr.IsMeshReady() && !(mayReturn && OccultReturn.IsOnCooldown())) || DateTime.UtcNow > startBy), TimeSpan.MaxValue, name: "Wait for the zone map"))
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
            .Then(new WaitUntilStep(_ =>
            {
                if (route?.IsCompleted != false || DateTime.UtcNow > giveUpAt)
                {
                    return new ValueTask<bool>(true);
                }

                // A trip stopped at a shard leaves this window open, and MTR then waits for you on every trip after it.
                if (IsWindowLeftOpen(OccultCrescentHelper.IsAethernetWindowOpen(), DateTime.UtcNow, ref windowOpenSince))
                {
                    windowOpenSince = null;
                    OccultCrescentHelper.CloseAethernetWindow();
                    logger.Info("Closed an Aethernet window that was left open");
                }

                return new ValueTask<bool>(false);
            }, TimeSpan.MaxValue, name: "Wait for MappingTheRealm route"))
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
