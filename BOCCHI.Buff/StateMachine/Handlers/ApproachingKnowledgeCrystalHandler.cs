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

        bool manual = memory.TryRemember<ManualBuffRunMemory>(out ManualBuffRunMemory _);
        bool inRange = zone.IsInBuffCastRange(player.Position);

        if (inRange)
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

        BuffZone? buffZone = zone.GetBuffZone();
        KnowledgeCrystalData closest = crystals[0];
        Vector3 destination = buffZone is { } bz
            && Vector3.DistanceSquared(closest.Position, bz.Center) <= 900f
                ? bz.GetApproachPoint(player.Position)
                : closest.Position.GetApproachPosition(player.Position, CrystalApproachRange);

        float distToDest = player.Position.Distance2D(destination);

        // The approach point moves with you, so a running trip must not be replaced every tick.
        if (distToDest > ArrivalRadius + ArrivalSlack && !trip.IsRunning)
        {
            trip.Go(destination, ArrivalRadius);
        }

        return null;
    }
}
