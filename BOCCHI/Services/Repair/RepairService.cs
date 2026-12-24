using BOCCHI.Common.Config;
using BOCCHI.Common.Services;
using BOCCHI.Common.Steps;
using Dalamud.Plugin.Services;
using ECommons;
using FFXIVClientStructs.FFXIV.Component.GUI;
using FFXIVClientStructs.FFXIV.Client.Game;
using Ocelot.Chain;
using Ocelot.Chain.Extensions;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;

namespace BOCCHI.Services.Repair;

public class RepairService(
    IChainFactory chains,
    AutomatorConfig config,
    IObjectTable objects,
    IDataManager data,
    IPlayer player,
    IPathfinder pathfinder,
    IPluginLog log
) : IRepairService
{
    private static readonly string[] RepairWindows = ["SelectYesno", "Repair", "SelectIconString"];

    public unsafe void CleanUpAfterFailure()
    {
        pathfinder.Stop();
        foreach (string name in RepairWindows)
        {
            if (GenericHelpers.TryGetAddonByName(name, out AtkUnitBase* addon) && addon->IsVisible)
            {
                addon->Close(true);
            }
        }
    }

    public unsafe bool ShouldRepair()
    {
        if (!TryGetEquipped(out InventoryContainer* equipped))
        {
            return false;
        }

        for (int i = 0; i < equipped->Size; i++)
        {
            InventoryItem* item = equipped->GetInventorySlot(i);
            if (item is null)
            {
                continue;
            }

            if (Convert.ToInt32(Convert.ToDouble(item->Condition) / 30000.0 * 100.0) <= config.AutoRepairThreshold)
            {
                return true;
            }
        }

        return false;
    }

    public IChain Repair()
    {
        IChain chain = chains.Create("Repairs");
        chain.Then<UnmountStep>();

        bool menderNearby = RepairNpc.TryFindNearby(
            objects,
            data,
            player.Position,
            out _,
            out _);

        if (ShouldUseMender(config.AutoRepairMethod, menderNearby))
        {
            log.Debug("Repair chain: mender NPC (nearby={Nearby})", menderNearby);
            chain.Then<NpcRepairStep>()
                .Then(() => ShouldRepair() ? StepResult.Success() : StepResult.Break(), "Repairs::StillNeeded")
                .Then<RepairStep>();
        }
        else
        {
            log.Debug("Repair chain: self-repair (method={Method}, menderNearby={Nearby})",
                config.AutoRepairMethod,
                menderNearby);
            chain.Then<RepairStep>();
        }

        return chain;
    }

    internal static bool ShouldUseMender(AutoRepairMethod method, bool menderNearby) => method switch
    {
        AutoRepairMethod.MenderNpc => true,
        AutoRepairMethod.PreferMender => menderNearby,
        _ => false,
    };

    private static unsafe bool TryGetEquipped(out InventoryContainer* equipped)
    {
        equipped = null;

        InventoryManager* inventory = InventoryManager.Instance();
        if (inventory == null)
        {
            return false;
        }

        equipped = inventory->GetInventoryContainer(InventoryType.EquippedItems);
        if (equipped == null || !equipped->IsLoaded)
        {
            equipped = null;
            return false;
        }

        return true;
    }
}
