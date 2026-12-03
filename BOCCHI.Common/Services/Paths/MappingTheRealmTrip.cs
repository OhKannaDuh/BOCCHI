using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Data.Zones;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Ocelot.Chain;
using Ocelot.Extensions;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using System.Numerics;
using ECommonsPlayer = ECommons.GameHelpers.Player;

namespace BOCCHI.Common.Services.Paths;

public sealed class MappingTheRealmTrip(
    string chainName,
    float widenTo,
    IChainFactory chains,
    IChainManager manager,
    IMappingTheRealmIpc mtr,
    IPathfinder pathfinder,
    IVNavmeshIpc vnav,
    IZoneProvider zones,
    ICondition conditions,
    IGameGui gui,
    ILogger logger)
{
    public const float SameFloorHeight = 12f;

    private readonly string returnChainName = chainName + "::Return";

    private Task<ChainResult>? returning;

    private Task<ChainResult>? route;

    private bool asked;

    private Vector3 target;

    private float radius;

    private MovementOptions? options;

    private uint? objectId;

    private long lastAskedMs;

    private Vector3? failedObjectAt;

    // A fight during Return-first must not hold a caller that waits on IsRunning until the 120 s Return timeout.
    public bool IsRunning => (returning is { IsCompleted: false } && !conditions[ConditionFlag.InCombat]) || route is { IsCompleted: false };

    public bool HeadsForObject => IsRunning && objectId != null;

    public Vector3 Target => target;

    public bool Failed => route is { IsCompleted: true } done && (!done.IsCompletedSuccessfully || done.Result?.IsSuccess != true);

    public bool Arrived => route is { IsCompletedSuccessfully: true } done && done.Result?.IsSuccess == true;

    // MTR fails a trip it ended beside an object it can't target (a carrot while mounted) or beside ground it doesn't know.
    public bool Reached(Vector3 player, Vector3 point, float within) =>
        Arrived
        || (Failed && player.Distance2D(point) <= within && MathF.Abs(player.Y - point.Y) <= SameFloorHeight);

    public void Go(Vector3 destination, float radius = 0f, MovementOptions? movement = null, uint? baseId = null, bool returnFirst = false)
    {
        lastAskedMs = Environment.TickCount64;

        // An object trip that failed and is asked for again only fails again; walk to the area around it instead.
        if (failedObjectAt is { } failedAt)
        {
            if (failedAt.Distance2D(destination) > 2f)
            {
                failedObjectAt = null;
            }
            else
            {
                baseId = null;
            }
        }

        // A coffer or carrot at the edge of the loaded area drops in and out (and its radius with it); restarting each time looped every 1.5 s.
        bool objectChanged = baseId != null && objectId != baseId;
        bool sameRadius = this.radius == radius || (baseId == null && objectId != null);
        if (asked && target.Distance2D(destination) <= 2f && sameRadius && Equals(options, movement) && !objectChanged)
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
            returning = manager.Manage(ReturnToBaseCamp.Append(chains.Create(returnChainName), zones, conditions, gui, pathfinder, vnav));
            return;
        }

        StartRoute();
    }

    // A finished pad, a Return or a Treasure Sight cast stops asking for the trip without cancelling it.
    public void CancelIfUnused()
    {
        // Callers skip the aethernet load screen; cancelling there made the next trip Return to camp again, in a loop.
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

    public void Cancel(bool brokenByFight = false)
    {
        // A hunt stops its chains before calling this (Treasure Sight), and a fight breaks a route that works; counting either as failed made the next trip stop short of the coffer.
        if (Failed && objectId != null && !brokenByFight && route is not { IsCompletedSuccessfully: true, Result.IsCanceled: true })
        {
            failedObjectAt = target;
        }

        if (returning is { IsCompleted: false } || route is { IsCompleted: false })
        {
            manager.CancelWhere(name => name == chainName || name == returnChainName);
        }

        asked = false;
        returning = null;
        route = null;
    }

    private bool ShouldReturnFirst(Vector3 destination) =>
        !conditions[ConditionFlag.InCombat]
        && OccultReturn.CanCast()
        && MappingTheRealmRoute.ShouldReturnFirst(ECommonsPlayer.Position, destination, zones.GetZone().GetStartingPosition());

    private void StartRoute() =>
        route = manager.Manage(MappingTheRealmRoute.Build(
            chains.Create(chainName),
            mtr,
            pathfinder,
            vnav,
            logger,
            zones.GetZone().TerritoryType,
            target,
            radius,
            options,
            objectId,
            widenTo));
}

public sealed class MappingTheRealmTrips(
    IChainFactory chains,
    IChainManager manager,
    IMappingTheRealmIpc mtr,
    IPathfinder pathfinder,
    IVNavmeshIpc vnav,
    IZoneProvider zones,
    ICondition conditions,
    IGameGui gui,
    ILogger<MappingTheRealmTrips> logger)
{
    public const float WidenTo = 15f;

    public MappingTheRealmTrip Create(string chainName, float widenTo = WidenTo) =>
        new(chainName, widenTo, chains, manager, mtr, pathfinder, vnav, zones, conditions, gui, logger);

    public CampReturnSession CreateCampReturn(string chainPrefix) =>
        new(chainPrefix, Create(chainPrefix + "::Walk"), chains, manager, zones, conditions, gui, pathfinder, vnav);
}
