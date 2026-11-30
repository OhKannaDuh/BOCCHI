using System.Numerics;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services.Paths;
using BOCCHI.Common.Targeting;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using ECommons.Throttlers;
using Ocelot.Actions;
using Ocelot.Extensions;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Pathfinding.Extensions;
using Ocelot.Services.PlayerState;

namespace BOCCHI.Automator.StateMachine.Handlers;

internal static class CombatActivityHandler
{
    private const float HitboxEdgeTolerance = 1f;

    private const float RangedStandoffRange = 15f;

    private const float DismountRange = 20f;

    private const float ReaimDistance = 3f;

    public static bool HandleTargets(
        IGameObject player,
        IPlayer playerState,
        IEnumerable<IBattleNpc> targets,
        ICondition conditions,
        MappingTheRealmTrip trip,
        string throttlePrefix,
        bool shouldApproachTarget,
        bool stopPathfinderInCombat = false
    )
    {
        List<IBattleNpc> list = targets as List<IBattleNpc> ?? targets.ToList();
        IBattleNpc? target = TargetHelper.Select(list, player.Position, preferCentroid: false);
        if (target == null)
        {
            return false;
        }

        bool isMelee = playerState.IsMelee();
        float distance = player.Position.Distance2D(target.Position) - target.HitboxRadius;
        bool nearTarget = distance <= DismountRange;

        if (nearTarget && DismountAssist.IsMounted(conditions))
        {
            DismountAssist.TryDismount(conditions);
            trip.Cancel();
            return false;
        }

        if (stopPathfinderInCombat && conditions[ConditionFlag.InCombat])
        {
            trip.Cancel();
            return true;
        }

        if (IsInEngagementRange(distance, isMelee))
        {
            trip.Cancel();
            return true;
        }

        if (!shouldApproachTarget || !EzThrottler.Throttle($"{throttlePrefix}::Approach", 500))
        {
            return false;
        }

        PathToEngagement(player, target, isMelee, trip);
        return false;
    }

    private static bool IsInEngagementRange(float distancePastHitbox, bool isMelee)
    {
        return isMelee
            ? distancePastHitbox <= HitboxEdgeTolerance
            : distancePastHitbox <= RangedStandoffRange + 0.5f;
    }

    private static void PathToEngagement(
        IGameObject player,
        IBattleNpc target,
        bool isMelee,
        MappingTheRealmTrip trip
    )
    {
        Vector3 aim = isMelee
            ? target.Position
            : target.Position.GetApproachPosition(player.Position, target.HitboxRadius + RangedStandoffRange);
        float radius = isMelee ? Math.Max(0.5f, target.HitboxRadius + HitboxEdgeTolerance) : 1f;

        // Restarting MappingTheRealm on every small step of the target stalls the approach.
        if (trip.IsRunning && trip.Target.Distance2D(aim) < ReaimDistance)
        {
            return;
        }

        trip.Cancel();
        trip.Go(aim, radius, MovementOptions.OnFoot);
    }
}
