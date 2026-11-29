using Ocelot.Chain;
using Ocelot.Chain.Extensions;
using Ocelot.Chain.Middleware.Chain;
using Ocelot.Chain.Middleware.Step;
using Ocelot.Chain.Steps;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using System.Numerics;

namespace BOCCHI.Common.Services.Paths;

public static class MappingTheRealmRoute
{
    private static readonly TimeSpan RouteTimeout = TimeSpan.FromMinutes(10);

    private const float FloorSnapExtents = 5f;

    private static readonly TimeSpan StartWait = TimeSpan.FromSeconds(10);

    public static IChain Build(
        IChain chain,
        IMappingTheRealmIpc mtr,
        IPathfinder pathfinder,
        IVNavmeshIpc vnav,
        ILogger logger,
        uint territory,
        Vector3 destination,
        float radius,
        MovementOptions? options = null)
    {
        Task? route = null;
        DateTime giveUpAt = DateTime.MaxValue;
        DateTime startBy = DateTime.MaxValue;
        return chain
            .UseMiddleware<LogChainMiddleware>()
            .UseMiddleware(new RetryChainMiddleware(logger)
            {
                DelayMs = 500,
                MaxAttempts = 2,
            })
            .UseStepMiddleware<RunOnMainThreadMiddleware>()
            .Then(_ =>
            {
                startBy = DateTime.UtcNow + StartWait;
                return StepResult.Success();
            }, "Plan MappingTheRealm route")
            // MTR runs one route at a time on vnav's mesh; a route asked for while either is busy fails.
            .Then(new WaitUntilStep(_ => new ValueTask<bool>((vnav.IsNavmeshReady() && !mtr.IsPathing()) || DateTime.UtcNow > startBy), TimeSpan.MaxValue, name: "Wait for MappingTheRealm to be free"))
            .Then((_, token) =>
            {
                if (!mtr.IsAvailable)
                {
                    return new ValueTask<StepResult>(StepResult.Failure("MappingTheRealm is not loaded"));
                }

                // The area check includes height, so an authored point floating above the ground found no area.
                Vector3 target = pathfinder.SnapToMesh(destination, FloorSnapExtents);
                route = radius > 0f
                    ? mtr.PathToArea(territory, target, radius, true, token, options)
                    : mtr.PathTo(territory, target, token, options);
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
