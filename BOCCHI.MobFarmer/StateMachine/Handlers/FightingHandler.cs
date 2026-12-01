using BOCCHI.Common.Data.SupportJobs;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services.Paths;
using BOCCHI.Common.Targeting;
using BOCCHI.MobFarmer.Data;
using BOCCHI.MobFarmer.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using ECommons.Throttlers;
using Ocelot.Extensions;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;
using Ocelot.States.Flow;
using System.Numerics;

namespace BOCCHI.MobFarmer.StateMachine.Handlers;

public class FightingHandler
(
    MobFarmerConfig config,
    AutomatorConfig automatorConfig,
    MappingTheRealmTrips trips,
    IMobFarmer farmer,
    IFarmerCombatController combat,
    IMobScanner scanner,
    ITargetManager targets,
    ICondition conditions,
    IPathfinder pathfinder,
    IPlayer player,
    ILogger<FightingHandler> logger
) : FlowStateHandler<FarmerPhase>(FarmerPhase.Fighting)
{
    private const float HomeArriveRange = 2f;

    private readonly MappingTheRealmTrip trip = trips.Create("MobFarmer::Home", widenTo: 0f);

    public override void Enter()
    {
        base.Enter();
        // Stacking may still be walking — BossMod AI cannot dodge while vnav owns movement.
        trip.Cancel();
        pathfinder.Stop();
        combat.EnableFighting();
    }

    public override void Exit(FarmerPhase next)
    {
        PhantomJobChangeGate.NoteCombatEnded();
        combat.Disable();
        trip.Cancel();
        base.Exit(next);
    }

    public override FarmerPhase? Handle()
    {
        List<IBattleNpc> inCombat = scanner.InCombat.ToList();
        bool anyInCombat = inCombat.Count > 0;
        bool useAi = automatorConfig.CombatAutorotation.UsesCombatAutomation();

        if (anyInCombat || conditions[ConditionFlag.InCombat])
        {
            trip.Cancel();
            combat.EnableFighting();
            if (DismountAssist.TryDismount(conditions))
            {
                return null;
            }

            if (!useAi
                && config.ShouldHandleTargeting
                && inCombat.Count > 0
                && EzThrottler.Throttle("MobFarmer::Fighting::Target", 250))
            {
                IBattleNpc? target = TargetHelper.Select(inCombat, player.Position, config.ForceTargetCentralEnemy);
                if (target != null)
                {
                    targets.Target = target;
                }
            }

            if (useAi)
            {
                pathfinder.Stop();
            }

            return null;
        }

        combat.Disable();

        bool shouldReturnHome = config.ReturnToStartInWaitingPhase
                                && player.Position.Distance2D(farmer.StartingPoint) >= config.MinEuclideanDistanceToReturnHome;

        if (shouldReturnHome)
        {
            float homeDistance = player.Position.Distance2D(farmer.StartingPoint);

            if (trip.Failed)
            {
                logger.Info("Mob Farmer: could not return home — resuming from here");
                trip.Cancel();
                return FarmerPhase.Waiting;
            }

            trip.Go(farmer.StartingPoint, HomeArriveRange);
            return homeDistance <= HomeArriveRange ? FarmerPhase.Waiting : null;
        }

        trip.Cancel();
        pathfinder.Stop();
        return FarmerPhase.Waiting;
    }
}
