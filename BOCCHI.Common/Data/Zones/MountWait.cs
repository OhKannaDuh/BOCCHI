using FFXIVClientStructs.FFXIV.Client.Game.Control;
using Ocelot.Actions;

namespace BOCCHI.Common.Data.Zones;

public static class MountWait
{
    public static unsafe void ClearHardAndSoftTarget()
    {
        TargetSystem* targets = TargetSystem.Instance();
        if (targets == null)
        {
            return;
        }

        targets->Target = null;
        targets->SoftTarget = null;
    }

    public static void TryCast(uint preferredMountId = 0)
    {
        ClearHardAndSoftTarget();

        Ocelot.Actions.Action mount = Actions.Mount(preferredMountId);
        if (mount.CanCast())
        {
            mount.Cast();
            return;
        }

        if (preferredMountId != 0 && Actions.MountRoulette.CanCast())
        {
            Actions.MountRoulette.Cast();
        }
    }
}
