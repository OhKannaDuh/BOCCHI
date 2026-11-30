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
    private readonly MappingTheRealmTrip trip = trips.Create("Buff::Crystal");

    private const float CrystalInteractionRange = 5f;

    private const float CrystalApproachRange = CrystalInteractionRange - 1.25f;

    private const float ArrivalRadius = AethernetNavigation.PathfindArrivalRadius;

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

        BuffZone? buffZone = zone.GetBuffZone();
        KnowledgeCrystalData closest = crystals[0];
        bool atBuffZone = buffZone is { } bz && Vector3.DistanceSquared(closest.Position, bz.Center) <= 900f;
        Vector3 destination = atBuffZone
            ? buffZone!.Value.GetApproachPoint(player.Position)
            : closest.Position.GetApproachPosition(player.Position, CrystalApproachRange);

        // The approach point sits inside the crystal's collision, so MTR needs some room to find ground; still well inside cast range.
        float area = atBuffZone ? 1f : CrystalInteractionRange - CrystalApproachRange - 0.25f;

        float distToDest = player.Position.Distance2D(destination);
        bool manual = memory.TryRemember<ManualBuffRunMemory>(out ManualBuffRunMemory _);

        // Stopping on the first step into cast range left you on its very edge; let the trip finish its spot.
        if (zone.IsInBuffCastRange(player.Position) && (!trip.IsRunning || distToDest <= area + ArrivalSlack))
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
            if (pathfinder.GetState() == PathfindingState.Idle)
            {
                // Crystal pads sit on aetheryte mesh — floor snap jumps to the wrong side.
                pathfinder.PathfindAndMoveTo(new(destination) { DistanceThreshold = ArrivalRadius, ShouldSnapToFloor = false });
            }
        }
        // The approach point moves with you, so a running trip must not be replaced every tick.
        else if (distToDest > ArrivalRadius + ArrivalSlack && !trip.IsRunning)
        {
            trip.Go(destination, area);
        }

        return null;
    }
}
