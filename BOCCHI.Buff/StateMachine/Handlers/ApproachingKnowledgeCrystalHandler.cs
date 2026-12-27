using BOCCHI.Common.Services.Paths;
using BOCCHI.Buff.Data;
using BOCCHI.Common.Data.KnowledgeCrystals;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;
using Ocelot.States.Flow;

namespace BOCCHI.Buff.StateMachine.Handlers;

public class ApproachingKnowledgeCrystalHandler
(
    IZoneProvider zones,
    IPlayer player,
    IPathfinder pathfinder,
    ICondition conditions,
    IAutomatorMemory memory,
    IObjectTable objects,
    MappingTheRealmTrips trips
) : FlowStateHandler<BuffState>(BuffState.ApproachingKnowledgeCrystal)
{
    private readonly MappingTheRealmTrip trip = trips.Create("Buff::Crystal", partialWithin: 0f);

    private const float CrystalInteractionRange = 5f;

    private const float CrystalApproachRange = CrystalInteractionRange - 1.25f;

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

        // Let the trip finish; stopping at the first step in cast range left you on its very edge.
        if (zone.IsInBuffCastRange(player.Position) && !trip.IsRunning)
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

        trip.GoToStandSpot(crystals[0].Position, player.Position, CrystalApproachRange, objects);
        return null;
    }
}
