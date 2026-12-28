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
    IPathfinder pathfinder,
    IZoneProvider zones,
    ICondition conditions,
    ILogger logger)
{
    public const float SameFloorHeight = 12f;

    private readonly string returnChainName = chainName + "::Return";

    private Task<ChainResult>? returning;

    private Task<ChainResult>? route;

    private Task<Vector3[]>? spotCheck;

    private Vector3 spotChecked;

    private readonly List<Vector3> cutOff = [];

    private bool asked;

    private Vector3 target;

    private float radius;

    private MovementOptions? options;

    private uint? objectId;

    private long lastAskedMs;

    // Don't count Return as running in combat, or callers wait for its 120 s timeout.
    public bool IsRunning => (returning is { IsCompleted: false } && !conditions[ConditionFlag.InCombat]) || route is { IsCompleted: false } || spotCheck is { IsCompleted: false };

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

    public void Go(Vector3 destination, float radius = 0f, MovementOptions? movement = null, uint? baseId = null, bool returnFirst = false)
    {
        lastAskedMs = Environment.TickCount64;

        // A coffer or carrot at the edge of view comes and goes; restarting each time looped every 1.5 s.
        bool objectChanged = baseId != null && objectId != baseId;
        bool sameRadius = this.radius == radius || (baseId == null && objectId != null);
        if (asked && !Stopped && target.Distance2D(destination) <= 2f && sameRadius && Equals(options, movement) && !objectChanged)
        {
            if (returning != null && route == null && (returning.IsCompleted || conditions[ConditionFlag.InCombat]))
            {
                manager.CancelWhere(name => name == returnChainName);
                returning = null;
                StartRoute();
            }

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

        if (returnFirst && ShouldReturnFirst(destination))
        {
            logger.Debug("{Chain}: Return first, then travel to {Pos:F0}", chainName, destination);
            returning = manager.Manage(ReturnToBaseCamp.Append(chains.Create(returnChainName), zones, conditions, pathfinder));
            return;
        }

        StartRoute();
    }

    public void GoToStandSpot(
        Vector3 target,
        Vector3 player,
        float maxRange,
        IEnumerable<IGameObject> objects,
        Func<Vector3, bool>? inSight = null)
    {
        if (IsRunning)
        {
            return;
        }

        if (spotCheck is { } check)
        {
            spotCheck = null;
            if (Vector3.Distance(spotChecked, target) <= maxRange
                && check is { IsCompletedSuccessfully: true, Result: [.., Vector3 end] }
                && Vector3.Distance(end, spotChecked) <= StandingSpot.Reach)
            {
                Go(spotChecked, StandingSpot.Reach);
                return;
            }

            cutOff.Add(spotChecked);
        }
        else if (!EzThrottler.Throttle(chainName + "::StandSpot", 1000))
        {
            return;
        }

        // Cancel first: Go ignores a target close to the last one, even after that trip failed.
        Cancel();

        // 10 extra: MTR measures from ground beside the target, so a walk that just arrived would start again forever.
        if (player.Distance2D(target) > StandingSpot.LookRange + 10f)
        {
            Go(target, StandingSpot.LookRange);
        }
        else if (StandingSpot.Around(
                target,
                player,
                StandingSpot.Others(objects, player),
                point => mtr.GetFloor(point, StandingSpot.FloorSearch),
                inSight ?? (_ => true),
                maxRange).Where(spot => cutOff.All(other => Vector3.Distance(other, spot) > StandingSpot.CutOff)).ToArray() is [Vector3 spot, ..])
        {
            spotChecked = spot;
            spotCheck = mtr.CalculatePath(player, spot, CancellationToken.None);
        }
        else
        {
            cutOff.Clear();
            logger.Warning("{Chain}: no spot to stand within {Range:F1}y of {Target:F0}", chainName, maxRange, target);
        }
    }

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
        if (returning is { IsCompleted: false } || route is { IsCompleted: false })
        {
            manager.CancelWhere(name => name == chainName || name == returnChainName);
        }

        asked = false;
        spotCheck = null;
        returning = null;
        route = null;
    }

    private bool ShouldReturnFirst(Vector3 destination) =>
        !conditions[ConditionFlag.InCombat]
        && OccultReturn.CanCastSoon()
        && MappingTheRealmRoute.ShouldReturnFirst(
            ECommonsPlayer.Position,
            destination,
            zones.GetZone().GetStartingPosition(),
            MappingTheRealmRoute.UnlockedShards(zones.GetZone()));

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
        new(chainName, partialWithin, chains, manager, mtr, pathfinder, zones, conditions, logger);

    public CampReturnSession CreateCampReturn(string chainPrefix) =>
        new(chainPrefix, Create(chainPrefix + "::Walk"), chains, manager, zones, conditions, pathfinder);
}
