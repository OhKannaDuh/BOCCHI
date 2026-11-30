using BOCCHI.Common.Services.Paths;
using Ocelot.Chain;
using Ocelot.Extensions;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using System.Numerics;

namespace BOCCHI.Treasure.Hunt;

public sealed class HuntTravelLeg(
    string chainName,
    IChainFactory chains,
    IChainManager chainManager,
    IMappingTheRealmIpc mtr,
    IPathfinder pathfinder,
    IVNavmeshIpc vnav,
    ILogger logger)
{
    private Task<ChainResult>? leg;

    private Vector3? target;

    private bool onFoot;

    private long lastAskedMs;

    private uint? baseId;

    public bool IsRunning => leg is { IsCompleted: false };

    public bool HeadsForObject => IsRunning && baseId != null;

    public bool Arrived { get; private set; }

    public bool Failed { get; private set; }

    public bool TryTravel(Vector3 destination, uint territory, bool stayOnFoot, uint? objectId = null)
    {
        lastAskedMs = Environment.TickCount64;
        // A coffer or carrot at the edge of the loaded area drops in and out; swapping to a plain area route each time restarted the trip every 1.5 s.
        bool objectChanged = objectId != null && baseId != objectId;
        if (target is not { } current || current.Distance2D(destination) > 2f || objectChanged || stayOnFoot != onFoot)
        {
            if (target is { } previous)
            {
                logger.Debug(
                    "{Chain}: restarting the trip (moved {Moved:F0}y, object {Old}→{New}, on foot {WasOnFoot}→{OnFoot})",
                    chainName,
                    previous.Distance2D(destination),
                    baseId?.ToString() ?? "-",
                    objectId?.ToString() ?? "-",
                    onFoot,
                    stayOnFoot);
            }

            Cancel();
            target = destination;
            baseId = objectId;
            onFoot = stayOnFoot;
        }

        if (leg is { IsCompleted: true } done)
        {
            leg = null;
            if (done.IsCompletedSuccessfully && done.Result?.IsSuccess == true)
            {
                Arrived = true;
            }
            else
            {
                Failed = true;
                logger.Warning("MappingTheRealm could not reach {Pos:F0}", destination);
            }
        }

        if (!Failed && !Arrived && leg == null)
        {
            leg = chainManager.Manage(MappingTheRealmRoute.Build(
                chains.Create(chainName),
                mtr,
                pathfinder,
                vnav,
                logger,
                territory,
                destination,
                baseId != null ? ChainRecipes.OpenTreasureCofferChain.PreferredOpenDistance : HuntDistances.SpotArrivalRadius,
                onFoot ? MovementOptions.OnFoot : null,
                baseId));
        }

        return !Failed;
    }

    // A finished pad, a Return or a Treasure Sight cast stops asking for the leg without cancelling it.
    public void CancelIfUnused()
    {
        if (IsRunning && Environment.TickCount64 - lastAskedMs > 1000)
        {
            Cancel();
        }
    }

    public void Cancel()
    {
        if (leg is { IsCompleted: false })
        {
            chainManager.CancelWhere(name => name == chainName);
        }

        leg = null;
        target = null;
        Arrived = false;
        Failed = false;
    }
}
