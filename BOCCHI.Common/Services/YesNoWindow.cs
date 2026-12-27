using ECommons;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace BOCCHI.Common.Services;

public static unsafe class YesNoWindow
{
    public static AtkUnitBase* From(AgentId agent, params ulong[] kinds) =>
        Find(asker => asker.AgentInterface == AgentModule.Instance()->GetAgentByInternalId(agent)
                      && (kinds.Length == 0 || kinds.Contains(asker.EventKind)));

    // The game stores who asked after the window has opened, so this finds nothing during PostSetup.
    private static AtkUnitBase* Find(Predicate<AtkModule.AddonCallbackEntry> isAsker)
    {
        AtkUnitBase* window;
        for (int index = 1; (window = RaptureAtkUnitManager.Instance()->GetAddonByName("SelectYesno", index)) != null; index++)
        {
            if (GenericHelpers.IsAddonReady(window)
                && RaptureAtkModule.Instance()->AddonCallbackMapping.TryGetValue(window->Id, out AtkModule.AddonCallbackEntry asker, false)
                && isAsker(asker))
            {
                return window;
            }
        }

        return null;
    }
}
