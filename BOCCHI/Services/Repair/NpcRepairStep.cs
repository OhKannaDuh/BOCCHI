using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services.Paths;
using BOCCHI.Common.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using ECommons.Throttlers;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Ocelot.Chain;
using Ocelot.Chain.Extensions;
using Ocelot.Chain.Middleware.Step;
using Ocelot.Extensions;
using Ocelot.Services.PlayerState;
using System.Numerics;

namespace BOCCHI.Services.Repair;

public class NpcRepairStep
(
    IChainFactory chains,
    ICondition condition,
    IClientState clientState,
    IDalamudPluginInterface plugin,
    IGameGui gui,
    IObjectTable objects,
    IDataManager data,
    IPlayer player,
    MappingTheRealmTrips trips,
    IRepairService repairService
) : ChainRecipe(chains)
{
    private readonly MappingTheRealmTrip walk = trips.Create("NpcRepair::Walk", partialWithin: 0f);

    private readonly ICallGateSubscriber<CancellationToken, Task<(uint, string, uint, Vector3)[]>> getMenders =
        plugin.GetIpcSubscriber<CancellationToken, Task<(uint, string, uint, Vector3)[]>>("MappingTheRealm.GetMenders");

    private Task<(uint, string, uint, Vector3)[]>? menders;

    private Vector3 walkingTo;

    public override string Name => "NpcRepair";

    protected override IChain Compose(IChain chain)
    {
        return chain
            .UseStepMiddleware(new RetryStepMiddleware
            {
                DelayMs = 250,
                MaxAttempts = 240
            })
            .Then(_ => Tick(), "NpcRepair::Run");
    }

    private unsafe StepResult Tick()
    {
        if (condition[ConditionFlag.Occupied39]
            && !condition[ConditionFlag.OccupiedInQuestEvent])
        {
            return StepResult.Failure("Busy");
        }

        AddonRepair* repair = gui.GetAddonByName<AddonRepair>("Repair");
        bool repairOpen = repair != null && repair->AtkUnitBase.IsVisible;

        if (repairOpen)
        {
            walk.Cancel();

            AtkUnitBase* yesno = YesNoWindow.From(AgentId.Repair);
            if (yesno != null)
            {
                if (!EzThrottler.Throttle("NpcRepair::Yes", 500))
                {
                    return StepResult.Failure("Wait Yes");
                }

                try
                {
                    new AddonMaster.SelectYesno((nint)yesno).Yes();
                }
                catch
                {
                    return StepResult.Failure("Yes failed");
                }

                return StepResult.Failure("Confirming");
            }

            if (!repair->RepairAllButton->IsEnabled)
            {
                // A disabled button here means the window isn't ready yet, not that the repair is done.
                if (repairService.ShouldRepair())
                {
                    return StepResult.Failure("RepairAll not ready");
                }

                if (EzThrottler.Throttle("NpcRepair::Close", 500))
                {
                    repair->AtkUnitBase.FireCallbackInt(-1);
                }

                return StepResult.Success();
            }

            if (!EzThrottler.Throttle("NpcRepair::All", 750))
            {
                return StepResult.Failure("Wait RepairAll");
            }

            new AddonMaster.Repair((nint)repair).RepairAll();
            return StepResult.Failure("RepairAll clicked");
        }

        nint selectAddr = gui.GetAddonByName("SelectIconString", 1).Address;
        if (selectAddr != nint.Zero)
        {
            walk.Cancel();
            if (!RepairNpc.TryFindNearby(objects, data, player.Position, out _, out int menuIndex)
                || menuIndex < 0)
            {
                return StepResult.Failure("No repair menu index");
            }

            if (!EzThrottler.Throttle("NpcRepair::Menu", 750))
            {
                return StepResult.Failure("Wait menu");
            }

            try
            {
                new AddonMaster.SelectIconString(selectAddr).Entries[menuIndex].Select();
            }
            catch
            {
                return StepResult.Failure("Menu select failed");
            }

            return StepResult.Failure("Menu selected");
        }

        // Let it finish: talking at the first step in range put everyone in the same place.
        if (walk.IsRunning)
        {
            return WalkTo(walkingTo);
        }

        if (!RepairNpc.TryFindNearby(
                objects,
                data,
                player.Position,
                out IGameObject npc,
                out _))
        {
            return WalkToZoneMender();
        }

        if (npc.Position.Distance2D(player.Position) > RepairNpc.InteractRadius)
        {
            return WalkTo(npc.Position);
        }

        // The walk can end on the mount, and a mounted player can't talk to the mender.
        if (DismountAssist.TryDismount(condition))
        {
            return StepResult.Failure("Dismounting");
        }

        if (!EzThrottler.Throttle("NpcRepair::Interact", 1000))
        {
            return StepResult.Failure("Wait interact");
        }

        TargetSystem.Instance()->InteractWithObject(
            (FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject*)npc.Address,
            false);
        return StepResult.Failure("Interacted");
    }

    // Must succeed when there is no mender: a failure here would skip the self-repair that follows.
    private StepResult WalkToZoneMender()
    {
        try
        {
            menders ??= getMenders.InvokeFunc(CancellationToken.None);
        }
        catch
        {
            return StepResult.Success();
        }

        if (!menders.IsCompleted)
        {
            return StepResult.Failure("Finding a mender");
        }

        if (!menders.IsCompletedSuccessfully)
        {
            menders = null;
            return StepResult.Success();
        }

        // MappingTheRealm's own nearest mender may be in another zone, which would leave the Occult Crescent.
        if (!RepairNpc.TryPickZoneMender(menders.Result, clientState.TerritoryType, player.Position, out _, out Vector3 position))
        {
            return StepResult.Success();
        }

        return WalkTo(position);
    }

    private StepResult WalkTo(Vector3 mender)
    {
        walkingTo = mender;
        const float maxRange = RepairNpc.InteractRadius - StandingSpot.Reach;
        walk.GoToStandSpot(mender, player.Position, maxRange, objects, spot => StandingSpot.Sees(spot, mender));
        return StepResult.Failure("Walking to a mender");
    }
}
