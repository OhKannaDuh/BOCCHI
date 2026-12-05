using FFXIVClientStructs.FFXIV.Client.Game;
using Ocelot.Actions;

namespace BOCCHI.Common.Data.Aethernet;

public static class OccultReturn
{
    private const uint NotYetReady = 582;

    public static bool CanCast() => Status() == 0;

    // The last attack's recast blocks Return for a moment; without this, trips right after a fight walk the whole way.
    public static bool CanCastSoon() => Status() is 0 or NotYetReady;

    private static unsafe uint Status()
    {
        ActionManager* actions = ActionManager.Instance();
        return actions == null ? uint.MaxValue : actions->GetActionStatus(Actions.Return.Type, Actions.Return.Id);
    }

    public static bool Cast() => Actions.Return.Cast();
}
