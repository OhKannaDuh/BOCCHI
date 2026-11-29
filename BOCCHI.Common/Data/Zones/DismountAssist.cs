using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using ECommons.GameHelpers;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using Ocelot.Actions;

namespace BOCCHI.Common.Data.Zones;

public static class DismountAssist
{
    public static unsafe bool IsMounted(ICondition conditions)
    {
        if (conditions[ConditionFlag.Mounted] || conditions[ConditionFlag.RidingPillion])
        {
            return true;
        }

        return Player.Object is { Address: var address } && address != nint.Zero
               && ((BattleChara*)address)->IsMounted();
    }

    private static bool IsMountTransition(ICondition conditions) =>
        conditions[ConditionFlag.Mounting]
        || conditions[ConditionFlag.Mounting71]
        || conditions[ConditionFlag.MountOrOrnamentTransition];

    public static bool TryDismount(ICondition conditions) => TryDismount(conditions, null);

    public static bool TryDismount(ICondition conditions, System.Action<string>? report)
    {
        if (IsMountTransition(conditions))
        {
            return true;
        }

        bool mounted = IsMounted(conditions);

        if (!mounted)
        {
            // Dismounting leaves a landing beat where actions fail with "while jumping".
            return Player.IsJumping;
        }

        // Cast whatever IsJumping and CanCast say: the dismount hop counts as jumping and this action never reports castable.
        if (EzThrottler.Throttle("DismountAssist::Dismount", 250))
        {
            bool sent = Actions.Dismount.Cast();
            report?.Invoke(
                $"sent={sent} flags={conditions[ConditionFlag.Mounted]}/{conditions[ConditionFlag.RidingPillion]}"
                + $" character={mounted} jumping={Player.IsJumping}");
        }

        return true;
    }
}
