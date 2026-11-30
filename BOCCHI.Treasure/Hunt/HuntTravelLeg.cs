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

    private bool gaveUp;

    private bool onFoot;

    private long lastAskedMs;

    private uint? baseId;

    public bool IsRunning => leg is { IsCompleted: false };

    public bool Arrived { get; private set; }

    public bool TryTravel(Vector3 from, Vector3 destination, uint territory, bool stayOnFoot, uint? objectId = null)
    {
        lastAskedMs = Environment.TickCount64;
        if (target is not { } current || current.Distance2D(destination) > 2f || baseId != objectId)
        {
            Cancel();
            target = destination;
            baseId = objectId;
            gaveUp = false;
            Arrived = false;
        }

        if (stayOnFoot != onFoot)
        {
            Cancel();
            onFoot = stayOnFoot;
        }

        if (objectId == null && from.Distance2D(destination) <= HuntDistances.RouteHandoff)
        {
            Cancel();
            return false;
        }

        if (leg is { IsCompleted: true } done)
        {
            leg = null;
            if (!done.IsCompletedSuccessfully || done.Result?.IsSuccess != true)
            {
                gaveUp = true;
                logger.Warning("MappingTheRealm could not reach {Pos:F0}, walking there instead", destination);
            }
            else if (objectId != null)
            {
                Arrived = true;
            }
        }

        if (gaveUp)
        {
            return false;
        }

        if (Arrived)
        {
            return true;
        }

        if (leg == null)
        {
            vnav.Stop();
            leg = chainManager.Manage(MappingTheRealmRoute.Build(
                chains.Create(chainName),
                mtr,
                pathfinder,
                vnav,
                logger,
                territory,
                destination,
                objectId != null ? ChainRecipes.OpenTreasureCofferChain.PreferredOpenDistance : HuntDistances.RouteHandoff - 5f,
                onFoot ? MovementOptions.OnFoot : null,
                objectId));
        }

        return true;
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
    }
}
