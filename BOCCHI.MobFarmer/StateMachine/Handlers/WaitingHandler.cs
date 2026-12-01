using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services.Paths;
using BOCCHI.MobFarmer.Data;
using BOCCHI.MobFarmer.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Ocelot.Extensions;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;
using Ocelot.States.Flow;
using System.Numerics;

namespace BOCCHI.MobFarmer.StateMachine.Handlers;

public class WaitingHandler
(
    MobFarmerConfig config,
    MappingTheRealmTrips trips,
    IMobFarmer farmer,
    IMobScanner scanner,
    ICondition conditions,
    IObjectTable objects,
    IPlayer player,
    ILogger<WaitingHandler> logger
) : FlowStateHandler<FarmerPhase>(FarmerPhase.Waiting)
{
    private const float ArriveRange = 8f;

    private const float PathArriveRange = 2f;

    private readonly MappingTheRealmTrip trip = trips.Create("MobFarmer::ToSpot", widenTo: 0f);

    private DateTime? readySinceUtc;

    private bool loggedLowHp;

    public override void Exit(FarmerPhase next)
    {
        trip.Cancel();
        readySinceUtc = null;
        base.Exit(next);
    }

    public override FarmerPhase? Handle()
    {
        if (scanner.InCombat.Any() || conditions[ConditionFlag.InCombat])
        {
            return FarmerPhase.Fighting;
        }

        float homeDistance = player.Position.Distance2D(farmer.StartingPoint);
        if (farmer.NeedsApproachSpot)
        {
            if (homeDistance <= ArriveRange)
            {
                farmer.MarkArrivedAtSpot();
                trip.Cancel();
            }
            else if (trip.Failed)
            {
                logger.Info("Mob Farmer: could not reach farm spot — continuing from here");
                farmer.MarkArrivedAtSpot();
                trip.Cancel();
            }
            else
            {
                trip.Go(farmer.StartingPoint, PathArriveRange);
                return null;
            }
        }

        readySinceUtc ??= DateTime.UtcNow;
        int free = MobFarmerPack.CountTowardMinimum(
            scanner.NotInCombat.Where(o => !GatheringHandler.SkippedMobs.IsSkipped(o.GameObjectId, DateTime.UtcNow)),
            config.CountSpecialMobsTowardMinimum);
        if (!MobFarmerRules.ShouldStartPull(
                free,
                config.MinimumMobsToStartLoop,
                DateTime.UtcNow - readySinceUtc.Value,
                TimeSpan.FromSeconds(config.StackingTimeoutSeconds)))
        {
            return null;
        }

        // Pulling right after a fight (or a Phantom Oracle Starfall) at low HP died to the first hit.
        if (objects.LocalPlayer is { MaxHp: > 0 } me && me.CurrentHp * 100 < me.MaxHp * (uint)config.MinimumHpPercentToPull)
        {
            if (!loggedLowHp)
            {
                loggedLowHp = true;
                logger.Info("Mob Farmer: waiting for HP ({Hp}% of {Min}%) before the next pull", me.CurrentHp * 100 / me.MaxHp, config.MinimumHpPercentToPull);
            }

            return null;
        }

        loggedLowHp = false;
        return FarmerPhase.Buffing;
    }
}
