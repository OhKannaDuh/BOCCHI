using BOCCHI.Common.Services.Paths;
using BOCCHI.Buff.Data;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Data.KnowledgeCrystals;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Ocelot.Extensions;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;
using Ocelot.States.Flow;
using System.Numerics;

namespace BOCCHI.Buff.StateMachine.Handlers;

public class ApproachingKnowledgeCrystalHandler
(
    IZoneProvider zones,
    IPlayer player,
    IPathfinder pathfinder,
    ICondition conditions,
    IAutomatorMemory memory,
    MappingTheRealmTrips trips
) : FlowStateHandler<BuffState>(BuffState.ApproachingKnowledgeCrystal)
{
    private readonly MappingTheRealmTrip trip = trips.Create("Buff::Crystal", widenTo: 4.5f);

    private const float CrystalInteractionRange = 5f;

    private const float CrystalApproachRange = CrystalInteractionRange - 1.25f;

    private const float ArrivalSlack = AethernetNavigation.PathfindArrivalSlack;

    public override BuffState? Handle()
    {
        IZone zone = zones.GetZone();
        if (!zone.IsOccultCrescentZone())
        {
            return null;
        }

        List<KnowledgeCrystalData> crystals = zone.GetNearbyKnowledgeCrystals().ToList();
        if (crystals.Count == 0)
        {
            return BuffState.NoCrystalsFound;
        }

        KnowledgeCrystalData closest = crystals[0];
        float distToCrystal = player.Position.Distance2D(closest.Position);
        bool manual = memory.TryRemember<ManualBuffRunMemory>(out ManualBuffRunMemory _);

        // Let the trip finish; stopping at the first step in cast range left you on its very edge.
        if (zone.IsInBuffCastRange(player.Position) && (!trip.IsRunning || distToCrystal <= CrystalApproachRange + ArrivalSlack))
        {
            trip.Cancel();
            pathfinder.Stop();

            if (conditions[ConditionFlag.BetweenAreas]
                || conditions[ConditionFlag.BetweenAreas51]
                || DismountAssist.TryDismount(conditions))
            {
                return null;
            }

            return BuffState.ChoosingBuffToApply;
        }

        if (manual)
        {
            trip.Cancel();
            pathfinder.Stop();
            memory.Forget<ApplyingBuffsMemory>();
            memory.Forget<ManualBuffRunMemory>();
            memory.Forget<InquiringMindAttemptedMemory>();
            return null;
        }

        if (trip.Failed)
        {
            trip.Cancel();
        }

        // MTR finds no ground beside this crystal (South Horn, #229), so go to the crystal itself.
        if (distToCrystal > CrystalApproachRange + ArrivalSlack && !trip.IsRunning)
        {
            trip.Go(closest.Position, CrystalApproachRange, baseId: KnowledgeCrystalData.BaseId);
        }

        return null;
    }
}
