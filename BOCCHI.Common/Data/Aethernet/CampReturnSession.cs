using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services.Paths;
using Dalamud.Plugin.Services;
using Ocelot.Chain;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Services.Pathfinding;
using System.Numerics;
using ECommonsPlayer = ECommons.GameHelpers.Player;

namespace BOCCHI.Common.Data.Aethernet;

public sealed class CampReturnSession(
    string chainPrefix,
    MappingTheRealmTrip walk,
    IChainFactory chains,
    IChainManager chainManager,
    IZoneProvider zones,
    ICondition conditions,
    IGameGui gui,
    IPathfinder pathfinder)
{
    public enum TickResult
    {
        InProgress,
        Arrived,
        Failed,
    }

    private Task<ChainResult>? chain;

    public bool HasChain => chain is not null;

    public void Cancel()
    {
        walk.Cancel();
        if (chain is null)
        {
            return;
        }

        chainManager.CancelWhere(name => name.StartsWith(chainPrefix, StringComparison.Ordinal));
        chain = null;
        pathfinder.Stop();
    }

    public void Detach()
    {
        walk.Cancel();
        chain = null;
    }

    public TickResult Tick(bool blockedFromReturn)
    {
        IZone zone = zones.GetZone();
        Vector3 playerPosition = ECommonsPlayer.Position;
        if (zone.IsInBasecamp() && chain is null)
        {
            return TickResult.Arrived;
        }

        if (blockedFromReturn)
        {
            if (chain is not null)
            {
                chainManager.CancelWhere(name => name.StartsWith(chainPrefix, StringComparison.Ordinal));
                chain = null;
            }

            EnsureWalkTowardCamp(zone, playerPosition);
            return TickResult.InProgress;
        }

        if (chain is not null)
        {
            if (!chain.IsCompleted)
            {
                return TickResult.InProgress;
            }

            bool ok = chain.IsCompletedSuccessfully
                      && (chain.Result?.IsSuccess ?? false)
                      && zone.IsInBasecamp();
            chain = null;
            return ok ? TickResult.Arrived : TickResult.Failed;
        }

        if (zone.IsInBasecamp())
        {
            return TickResult.Arrived;
        }

        walk.Cancel();
        pathfinder.Stop();
        chain = chainManager.Manage(
            ReturnToBaseCamp.Append(
                chains.Create(chainPrefix),
                zones,
                conditions,
                gui,
                pathfinder));
        return TickResult.InProgress;
    }

    private void EnsureWalkTowardCamp(IZone zone, Vector3 playerPosition)
    {
        // The stand-off point moves with you; replacing a running walk every tick restarts it.
        if (walk.IsRunning)
        {
            return;
        }

        walk.Cancel();
        walk.Go(
            zone.GetMainAetheryte().GetCampStandOffPosition(playerPosition),
            AethernetNavigation.PathfindArrivalRadius,
            MovementOptions.OnFoot);
    }
}
