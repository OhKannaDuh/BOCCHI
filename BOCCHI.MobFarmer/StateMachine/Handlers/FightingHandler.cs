using BOCCHI.Common.Data.SupportJobs;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Targeting;
using BOCCHI.MobFarmer.Data;
using BOCCHI.MobFarmer.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using ECommons.Throttlers;
using Ocelot.Extensions;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;
using Ocelot.States.Flow;
using System.Numerics;

namespace BOCCHI.MobFarmer.StateMachine.Handlers;

public class FightingHandler
(
    MobFarmerConfig config,
    AutomatorConfig automatorConfig,
    IFarmerCombatController combat,
    IMobScanner scanner,
    ITargetManager targets,
    ICondition conditions,
    IPathfinder pathfinder,
    IPlayer player
) : FlowStateHandler<FarmerPhase>(FarmerPhase.Fighting)
{
    public override void Enter()
    {
        base.Enter();
        // Stop walking first: BossMod can't dodge while vnavmesh moves you.
        pathfinder.Stop();
        combat.EnableFighting();
    }

    public override void Exit(FarmerPhase next)
    {
        PhantomJobChangeGate.NoteCombatEnded();
        combat.Disable();
        base.Exit(next);
    }

    public override FarmerPhase? Handle()
    {
        List<IBattleNpc> inCombat = scanner.InCombat.ToList();
        bool anyInCombat = inCombat.Count > 0;
        bool useAi = automatorConfig.CombatAutorotation.UsesCombatAutomation();

        if (anyInCombat || conditions[ConditionFlag.InCombat])
        {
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

        pathfinder.Stop();
        return FarmerPhase.Waiting;
    }
}
