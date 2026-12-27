using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Ocelot.Chain;
using Ocelot.Chain.Extensions;
using Ocelot.Services.Pathfinding;

namespace BOCCHI.Common.Data.Aethernet;

public static class ReturnToBaseCamp
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(120);

    public static IChain Append(
        IChain chain,
        IZoneProvider zones,
        ICondition conditions,
        IPathfinder pathfinder)
    {
        string chainName = chain.Name;

        return chain
            .Then(_ =>
                {
                    pathfinder.Stop();

                    if (zones.GetZone().IsInBasecamp())
                    {
                        return StepResult.Success();
                    }

                    if (conditions[ConditionFlag.Unconscious])
                    {
                        return StepResult.Failure("Cannot Return while unconscious.");
                    }

                    if (conditions[ConditionFlag.InCombat])
                    {
                        return StepResult.Failure("Cannot Return while in combat.");
                    }

                    if (OccultReturn.CanCast())
                    {
                        OccultReturn.Cast();
                    }

                    return StepResult.Success();
                }, $"{chainName}::CastReturn")
            .WaitUntil(
                _ =>
                {
                    if (zones.GetZone().IsInBasecamp())
                    {
                        return ValueTask.FromResult(true);
                    }

                    if (conditions[ConditionFlag.Unconscious] || conditions[ConditionFlag.InCombat])
                    {
                        return ValueTask.FromResult(false);
                    }

                    TryConfirmReturnDialog();

                    if (OccultReturn.CanCast())
                    {
                        OccultReturn.Cast();
                    }

                    return ValueTask.FromResult(false);
                },
                Timeout,
                TimeSpan.FromMilliseconds(250),
                $"{chainName}::WaitForBasecamp");
    }

    private static unsafe void TryConfirmReturnDialog()
    {
        AtkUnitBase* prompt = YesNoWindow.From(AgentId.Return);
        if (prompt != null)
        {
            prompt->FireCallbackInt(0);
        }
    }
}
