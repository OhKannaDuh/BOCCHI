using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Data.Zones;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using ECommons.Throttlers;
using Ocelot.Chain;
using Ocelot.Extensions;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using System.Numerics;
using ECommonsPlayer = ECommons.GameHelpers.Player;

namespace BOCCHI.Common.Services.Paths;

public sealed class MappingTheRealmTrip(
    string chainName,
    float partialWithin,
    IChainFactory chains,
    IChainManager manager,
    IMappingTheRealmIpc mtr,
    IZoneProvider zones,
    ICondition conditions,
    ILogger logger)
{
    public const float SameFloorHeight = 12f;

    private Task<ChainResult>? route;

    private Task<float?>? spotCheck;

    private Vector3 spotChecked;

    private readonly List<Vector3> cutOff = [];

    private bool asked;

    private Vector3 target;

    private float radius;

    private MovementOptions? options;

    private uint? objectId;

    private long lastAskedMs;

    public bool IsRunning => route is { IsCompleted: false } || spotCheck is { IsCompleted: false };

    public bool HeadsForObject => IsRunning && objectId != null;

    public Vector3 Target => target;

    // Something else stopped it (a fight, a pause): not a failure, so the next Go starts it again.
    private bool Stopped => route is { IsCanceled: true } or { IsCompletedSuccessfully: true, Result.IsCanceled: true };

    public bool Failed => !Stopped && route is { IsCompleted: true } done && (!done.IsCompletedSuccessfully || done.Result?.IsSuccess != true);

    public bool Arrived => route is { IsCompletedSuccessfully: true } done && done.Result?.IsSuccess == true;

    // MTR can report a failure while you stand next to an object it can't target or ground it doesn't know.
    public bool Reached(Vector3 player, Vector3 point, float within) =>
        Arrived
        || (Failed && player.Distance2D(point) <= within && MathF.Abs(player.Y - point.Y) <= SameFloorHeight);

    public void Go(Vector3 destination, float radius = 0f, MovementOptions? movement = null, uint? baseId = null)
    {
        lastAskedMs = Environment.TickCount64;

        // A coffer or carrot at the edge of view comes and goes; restarting each time looped every 1.5 s.
        bool objectChanged = baseId != null && objectId != baseId;
        bool sameRadius = this.radius == radius || (baseId == null && objectId != null);
        if (asked && !Stopped && target.Distance2D(destination) <= 2f && sameRadius && Equals(options, movement) && !objectChanged)
        {
            return;
        }

        if (asked)
        {
            logger.Debug(
                "{Chain}: restarting the trip (moved {Moved:F0}y, object {Old}→{New})",
                chainName,
                target.Distance2D(destination),
                objectId?.ToString() ?? "-",
                baseId?.ToString() ?? "-");
        }

        Cancel();
        asked = true;
        target = destination;
        this.radius = radius;
        options = movement;
        objectId = baseId;

        StartRoute();
    }

    public void GoToStandSpot(
        Vector3 target,
        Vector3 player,
        float maxRange,
        IEnumerable<IGameObject> objects,
        Func<Vector3, bool>? inSight = null)
    {
        // Without this, a trip that was stopped during the check goes on to its spot.
        if (Stopped || Failed)
        {
            spotCheck = null;
        }

        bool walking = route is { IsCompleted: false };
        // Switching trips stops the player, and in the middle of a jump that drops them short.
        if (spotCheck is { IsCompleted: false }
            || (walking && radius != StandingSpot.ApproachRange)
            || conditions.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.Jumping, ConditionFlag.Casting, ConditionFlag.MountOrOrnamentTransition))
        {
            return;
        }

        // 10 extra: MTR measures from ground beside the target, so a walk that just arrived would start again forever.
        float away = player.Distance2D(target);
        bool arrived = !walking && away <= StandingSpot.ApproachRange + 10f;
        if (spotCheck is { } check)
        {
            spotCheck = null;
            float? length = Vector3.Distance(spotChecked, target) <= maxRange && check.IsCompletedSuccessfully ? check.Result : null;
            if (length <= (arrived ? float.MaxValue : StandingSpot.LongestWalk))
            {
                // Without Return: a trip that may use it waits up to 10 s while Return is on cooldown.
                Go(spotChecked, StandingSpot.Reach, new MovementOptions { UseAetherytes = false });
                return;
            }

            if (length == null)
            {
                cutOff.Add(spotChecked);
            }

            if (!arrived)
            {
                if (!walking)
                {
                    Go(target, StandingSpot.ApproachRange);
                }

                return;
            }
        }
        else if (!EzThrottler.Throttle(chainName + "::StandSpot", walking ? 100 : 1000))
        {
            return;
        }

        if (!walking)
        {
            // What was cut off from further away can be within reach from here.
            if (Arrived)
            {
                cutOff.Clear();
            }

            // Cancel first: Go ignores a target close to the last one, even after that trip failed.
            Cancel();
        }

        if (away <= StandingSpot.LookRange
            && StandingSpot.Around(
                target,
                player,
                StandingSpot.Others(objects, player),
                point => mtr.GetFloor(point, StandingSpot.FloorSearch),
                inSight ?? (_ => true),
                maxRange).Where(spot => cutOff.All(other => Vector3.Distance(other, spot) > StandingSpot.CutOff)).ToArray() is [Vector3 spot, ..])
        {
            spotChecked = spot;
            spotCheck = LengthTo(player, spot);
        }
        else if (arrived)
        {
            cutOff.Clear();
            logger.Warning("{Chain}: no spot to stand within {Range:F1}y of {Target:F0}", chainName, maxRange, target);
        }
        else if (!walking)
        {
            Go(target, StandingSpot.ApproachRange);
        }
    }

    private async Task<float?> LengthTo(Vector3 here, Vector3 spot) =>
        StandingSpot.Length(await mtr.CalculatePath(here, spot, CancellationToken.None), here, spot);

    // Some callers stop asking for a trip without cancelling it.
    public void CancelIfUnused()
    {
        // Don't cancel on a load screen: the next trip then returned to camp again, in a loop.
        if (conditions[ConditionFlag.BetweenAreas] || conditions[ConditionFlag.BetweenAreas51])
        {
            lastAskedMs = Environment.TickCount64;
            return;
        }

        if (IsRunning && Environment.TickCount64 - lastAskedMs > 1000)
        {
            Cancel();
        }
    }

    public void Cancel()
    {
        if (route is { IsCompleted: false })
        {
            manager.CancelWhere(name => name == chainName);
        }

        asked = false;
        spotCheck = null;
        route = null;
    }

    private void StartRoute() =>
        route = manager.Manage(MappingTheRealmRoute.Build(
            chains.Create(chainName),
            mtr,
            logger,
            zones.GetZone().TerritoryType,
            target,
            radius,
            options,
            objectId,
            partialWithin));
}

public sealed class MappingTheRealmTrips(
    IChainFactory chains,
    IChainManager manager,
    IMappingTheRealmIpc mtr,
    IPathfinder pathfinder,
    IZoneProvider zones,
    ICondition conditions,
    ILogger<MappingTheRealmTrips> logger)
{
    public const float PartialWithin = 15f;

    public MappingTheRealmTrip Create(string chainName, float partialWithin = PartialWithin) =>
        new(chainName, partialWithin, chains, manager, mtr, zones, conditions, logger);

    public CampReturnSession CreateCampReturn(string chainPrefix) =>
        new(chainPrefix, Create(chainPrefix + "::Walk"), chains, manager, zones, conditions, pathfinder);
}
