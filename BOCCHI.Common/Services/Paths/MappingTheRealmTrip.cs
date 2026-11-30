using BOCCHI.Common.Data.Zones;
using Ocelot.Chain;
using Ocelot.Extensions;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using System.Numerics;

namespace BOCCHI.Common.Services.Paths;

public sealed class MappingTheRealmTrip(
    string chainName,
    IChainFactory chains,
    IChainManager manager,
    IMappingTheRealmIpc mtr,
    IPathfinder pathfinder,
    IVNavmeshIpc vnav,
    IZoneProvider zones,
    ILogger logger)
{
    private Task<ChainResult>? route;

    private Vector3 target;

    private MovementOptions? options;

    public bool IsRunning => route is { IsCompleted: false };

    public Vector3 Target => target;

    public bool Failed => route is { IsCompleted: true } done && (!done.IsCompletedSuccessfully || done.Result?.IsSuccess != true);

    public bool Arrived => route is { IsCompletedSuccessfully: true } done && done.Result?.IsSuccess == true;

    public void Go(Vector3 destination, float radius = 0f, MovementOptions? movement = null)
    {
        if (route != null && target.Distance2D(destination) <= 1.5f && Equals(options, movement))
        {
            return;
        }

        Cancel();
        target = destination;
        options = movement;
        route = manager.Manage(MappingTheRealmRoute.Build(
            chains.Create(chainName),
            mtr,
            pathfinder,
            vnav,
            logger,
            zones.GetZone().TerritoryType,
            destination,
            radius,
            movement));
    }

    public void Cancel()
    {
        if (IsRunning)
        {
            manager.CancelWhere(name => name == chainName);
        }

        route = null;
    }
}

public sealed class MappingTheRealmTrips(
    IChainFactory chains,
    IChainManager manager,
    IMappingTheRealmIpc mtr,
    IPathfinder pathfinder,
    IVNavmeshIpc vnav,
    IZoneProvider zones,
    ILogger<MappingTheRealmTrips> logger)
{
    public MappingTheRealmTrip Create(string chainName) =>
        new(chainName, chains, manager, mtr, pathfinder, vnav, zones, logger);
}
