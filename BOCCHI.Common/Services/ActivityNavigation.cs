using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services.Paths;
using Ocelot.Chain;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;
using System.Numerics;

namespace BOCCHI.Common.Services;

public class ActivityNavigation
(
    IChainFactory chains,
    IChainManager manager,
    IZoneProvider zones,
    IPathfinder pathfinder,
    IVNavmeshIpc vnav,
    IMappingTheRealmIpc mtr,
    IPlayer player,
    CriticalEncounterGeometry geometry,
    ILogger<ActivityNavigation> logger
) : IActivityNavigation
{
    private const string ChainPrefix = "ActivityGoto::";

    private Task<ChainResult>? travel;

    public bool CanPathfind => vnav.IsNavmeshReady() && mtr.IsAvailable;

    public bool IsBusy => travel is { IsCompleted: false };

    public void Cancel()
    {
        CancelActivityChains();
        pathfinder.Stop();
    }

    public void PathTo(Vector3 destination, string name, string id) =>
        StartPath(destination, name, id, treatAsActivity: true);

    public void PathToPoint(Vector3 destination, string name, string id) =>
        StartPath(destination, name, id, treatAsActivity: false);

    private void StartPath(Vector3 destination, string name, string id, bool treatAsActivity)
    {
        if (!CanPathfind)
        {
            logger.Warning("MappingTheRealm or the navmesh is not ready — cannot travel to {Name}", name);
            return;
        }

        CancelActivityChains();
        Vector3 approach = destination;
        if (treatAsActivity)
        {
            if (NavigationApproach.TryResolveCriticalEncounterApproach(
                    zones.GetZone(), geometry, destination, player.Position, out approach, out _, out bool alreadyAtCeRing))
            {
                if (alreadyAtCeRing)
                {
                    logger.Debug("Already inside CE wait area for {Name} — not pathing into the center", name);
                    pathfinder.Stop();
                    return;
                }
            }
            else
            {
                approach = NavigationApproach.GetEventPosition(destination, player.Position);
            }
        }

        logger.Debug("Travelling to {Name} at {Destination:f1}", name, approach);
        travel = manager.Manage(MappingTheRealmRoute.Build(
            chains.Create($"{ChainPrefix}Path::{id}"),
            mtr,
            pathfinder,
            vnav,
            logger,
            zones.GetZone().TerritoryType,
            approach,
            treatAsActivity ? NavigationConstants.EventArrivalRadius : 0f));
    }

    private void CancelActivityChains() =>
        manager.CancelWhere(name => name.StartsWith(ChainPrefix, StringComparison.Ordinal));
}
