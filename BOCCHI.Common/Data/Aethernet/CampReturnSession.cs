using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services.Paths;
using Dalamud.Plugin.Services;
using Ocelot.Chain;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.Pathfinding;
using System.Numerics;

namespace BOCCHI.Common.Data.Aethernet;

public sealed class CampReturnSession(string chainPrefix, MappingTheRealmTrip walk)
{
    public enum TickResult
    {
        InProgress,
        Arrived,
        Failed,
    }

    private Task<ChainResult>? chain;

    public bool HasChain => chain is not null;

    public void Cancel(IChainManager chainManager, IPathfinder pathfinder, IVNavmeshIpc vnav)
    {
        walk.Cancel();
        if (chain is null)
        {
            return;
        }

        chainManager.CancelWhere(name => name.StartsWith(chainPrefix, StringComparison.Ordinal));
        chain = null;
        pathfinder.Stop();
        vnav.Stop();
    }

    public void Detach()
    {
        walk.Cancel();
        chain = null;
    }

    public TickResult Tick(
        IZone zone,
        Vector3 playerPosition,
        bool blockedFromReturn,
        IZoneProvider zones,
        ICondition conditions,
        IGameGui gui,
        IPathfinder pathfinder,
        IVNavmeshIpc vnav,
        IChainManager chainManager,
        IChainFactory chains,
        bool waitForPathfindIdleOnArrive = false,
        Action? onCombatWalk = null)
    {
        if (zone.IsInBasecamp() && chain is null)
        {
            return waitForPathfindIdleOnArrive && vnav.IsPathfinding()
                ? TickResult.InProgress
                : TickResult.Arrived;
        }

        if (blockedFromReturn)
        {
            if (chain is not null)
            {
                chainManager.CancelWhere(name => name.StartsWith(chainPrefix, StringComparison.Ordinal));
                chain = null;
            }

            onCombatWalk?.Invoke();
            EnsureWalkTowardCamp(zone, playerPosition);
            return TickResult.InProgress;
        }

        if (chain is not null)
        {
            // Do not vnav.Stop() while the Return chain owns movement — that stuttered every tick.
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
            return waitForPathfindIdleOnArrive && vnav.IsPathfinding()
                ? TickResult.InProgress
                : TickResult.Arrived;
        }

        walk.Cancel();
        pathfinder.Stop();
        vnav.Stop();
        chain = chainManager.Manage(
            ReturnToBaseCamp.Append(
                chains.Create(chainPrefix),
                zones,
                conditions,
                gui,
                pathfinder,
                vnav));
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
