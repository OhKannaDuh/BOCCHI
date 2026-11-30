using BOCCHI.Common.Config;
using BOCCHI.Common.Services.Paths;
using BOCCHI.MobFarmer.Data;
using BOCCHI.MobFarmer.Services;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using Ocelot.Extensions;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;
using Ocelot.States.Flow;
using System.Numerics;

namespace BOCCHI.MobFarmer.StateMachine.Handlers;

public class StackingHandler
(
    MobFarmerConfig config,
    IMobFarmer farmer,
    IMobScanner scanner,
    MappingTheRealmTrips trips
) : FlowStateHandler<FarmerPhase>(FarmerPhase.Stacking)
{
    private readonly MappingTheRealmTrip trip = trips.Create("MobFarmer::Stack");

    private bool hasRunStack;

    public override void Enter()
    {
        base.Enter();
        hasRunStack = false;
    }

    public override FarmerPhase? Handle()
    {
        PathfindingState pathState = (trip.IsRunning ? PathfindingState.Moving : PathfindingState.Idle);

        if (hasRunStack)
        {
            if (pathState is PathfindingState.Moving or PathfindingState.Pathfinding)
            {
                if (TimeInState >= TimeSpan.FromSeconds(config.StackingTimeoutSeconds))
                {
                    trip.Cancel();
                    return FarmerPhase.Fighting;
                }

                return null;
            }

            hasRunStack = false;
            return FarmerPhase.Fighting;
        }

        List<IBattleNpc> inCombat = scanner.InCombat.ToList();
        if (inCombat.Count == 0)
        {
            return FarmerPhase.Waiting;
        }

        // The gathered pack is already chasing you; walking to the furthest one only ran the pack back across the spot.
        if (farmer.StackPoint is not { } destination)
        {
            return FarmerPhase.Fighting;
        }

        // Go ignores an unchanged target, even after that route failed.
        if (!trip.IsRunning)
        {
            trip.Cancel();
        }

        trip.Go(destination, 1f, MovementOptions.OnFoot);
        hasRunStack = true;

        return hasRunStack || TimeInState < TimeSpan.FromSeconds(config.StackingTimeoutSeconds) ? null : FarmerPhase.Fighting;
    }
}
