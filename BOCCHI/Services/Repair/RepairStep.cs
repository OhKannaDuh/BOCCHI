using BOCCHI.Common.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Ocelot.Actions;
using Ocelot.Chain;
using Ocelot.Chain.Extensions;
using Ocelot.Chain.Middleware.Step;

namespace BOCCHI.Services.Repair;

public class RepairStep
(
    IChainFactory chains,
    ICondition condition,
    IGameGui gui
) : ChainRecipe(chains)
{
    public override string Name
    {
        get => "Repair";
    }

    protected override IChain Compose(IChain chain)
    {
        return chain
            .UseStepMiddleware(new RetryStepMiddleware
            {
                DelayMs = 100,
                MaxAttempts = 30
            })
            .Then(_ =>
            {
                if (condition[ConditionFlag.Occupied39])
                {
                    return StepResult.Failure("Busy");
                }

                unsafe
                {
                    AddonRepair* repair = gui.GetAddonByName<AddonRepair>("Repair");
                    // Casting Repair again while its window is open closes it.
                    if (repair == null || !repair->AtkUnitBase.IsVisible)
                    {
                        Actions.Repair.Cast();
                    }

                    repair = gui.GetAddonByName<AddonRepair>("Repair");
                    if (repair == null || !repair->AtkUnitBase.IsVisible || !repair->RepairAllButton->IsEnabled)
                    {
                        return StepResult.Failure("Repair not open");
                    }

                    return StepResult.Success();
                }
            }, "Repair::Open")
            .Then(_ =>
            {
                if (condition[ConditionFlag.Occupied39])
                {
                    return StepResult.Failure("Busy");
                }

                unsafe
                {
                    AddonRepair* repair = gui.GetAddonByName<AddonRepair>("Repair");
                    if (repair == null || !repair->AtkUnitBase.IsVisible || !repair->RepairAllButton->IsEnabled)
                    {
                        return StepResult.Failure("Repair Addon not found");
                    }

                    new AddonMaster.Repair((nint)repair).RepairAll();

                    return StepResult.Success();
                }
            }, "Repair::Repair")
            .Then(_ =>
            {
                if (condition[ConditionFlag.Occupied39])
                {
                    return StepResult.Failure("Busy");
                }

                unsafe
                {
                    AddonRepair* repair = gui.GetAddonByName<AddonRepair>("Repair");
                    if (repair == null || !repair->AtkUnitBase.IsVisible || !repair->RepairAllButton->IsEnabled)
                    {
                        return StepResult.Failure("Repair Addon not found");
                    }

                    AtkUnitBase* yesno = YesNoWindow.From(AgentId.Repair);
                    if (yesno == null)
                    {
                        return StepResult.Failure("SelectYesno Addon not found");
                    }

                    try
                    {
                        new AddonMaster.SelectYesno((nint)yesno).Yes();
                        return StepResult.Success();
                    }
                    catch(Exception ex)
                    {
                        return StepResult.Failure(ex);
                    }
                }
            }, "Repair::Yes");
    }
}
