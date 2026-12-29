using FFXIVClientStructs.FFXIV.Client.Game;
using Ocelot.Actions;

namespace BOCCHI.Common.Data.Aethernet;

public static class OccultReturn
{
    public const uint ActionId = 41343; // Occult Return

    private const uint NotYetReady = 582;

    public static bool CanCast() => Status() == 0;

    public static bool IsOnCooldown() => Status() == NotYetReady;

    private static unsafe uint Status()
    {
        ActionManager* actions = ActionManager.Instance();
        return actions == null ? uint.MaxValue : actions->GetActionStatus(Actions.Return.Type, Actions.Return.Id);
    }

    public static bool Cast() => Actions.Return.Cast();
}
