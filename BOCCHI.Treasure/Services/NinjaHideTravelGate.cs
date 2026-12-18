using BOCCHI.Common.Config;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using ECommons.Throttlers;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.Pathfinding;
using Ocelot.Services.PlayerState;

namespace BOCCHI.Treasure.Services;

public sealed class NinjaHideTravelGate(
    NinjaHideAssist ninjaHide,
    IObjectTable objects,
    IPlayer player,
    ICondition conditions,
    TreasureConfig config,
    IVNavmeshIpc vnav,
    IPathfinder pathfinder,
    IPluginLog log)
{
    private readonly NinjaHideRouteGate route = new();

    public bool Required { get; private set; }

    public bool Apply(float enter, float exit, bool destinationNeedsHide = false)
    {
        if (!config.UseNinjaHideOnDangerousRoutes)
        {
            Clear();
            return true;
        }

        Update(enter, exit);
        if (!Required && destinationNeedsHide)
        {
            Required = true;
        }

        if (!Required)
        {
            ninjaHide.RestorePreviousGearsetWhenQuiet();
            return true;
        }

        if (conditions[ConditionFlag.InCombat])
        {
            return true;
        }

        if (ninjaHide.EnsureReady(config.NinjaGearsetNumber))
        {
            if (config.UseOccultSprintWhileHidden)
            {
                ninjaHide.TryOccultSprintWhileHidden();
            }

            return true;
        }

        // Keep walking while Hide recharges; standing still looked like a stall.
        if (ninjaHide.IsHideRecharging)
        {
            return true;
        }

        if (!ninjaHide.CanBecomeNinja(config.NinjaGearsetNumber))
        {
            // Don't clear Hide here, or the warning repeats every frame.
            if (EzThrottler.Throttle("NinjaHide::NoGearset", 10000))
            {
                log.Warning("Ninja Hide is on but the gearset is not a Ninja set and you are not on Ninja — skipping Hide for this threat");
            }

            Clear();
            return true;
        }

        vnav.Stop();
        pathfinder.Stop();
        return false;
    }

    public void MaintainDuringInteract((float Enter, float Exit)? recheck = null)
    {
        if (!config.UseNinjaHideOnDangerousRoutes || !Required)
        {
            return;
        }

        if (conditions[ConditionFlag.InCombat])
        {
            return;
        }

        if (recheck is { } distances)
        {
            Update(distances.Enter, distances.Exit);
            if (!Required)
            {
                return;
            }
        }

        _ = ninjaHide.EnsureReady(config.NinjaGearsetNumber);
    }

    public bool StillThreatened() =>
        route.ShouldKeepStealthForThreats(
            objects,
            player.Position,
            config.KnowledgeHideOffset,
            config.KnowledgeThreatExitDistance);

    // Hide can't be used in combat, so an on-foot trip here only dismounts you next to the attacker.
    public bool OutrunningOnMount => conditions[ConditionFlag.InCombat] && conditions[ConditionFlag.Mounted];

    // Mounting breaks Hide.
    public bool StayOnFoot() =>
        !OutrunningOnMount
        && (conditions[ConditionFlag.InCombat]
            || Required
            || (config.UseNinjaHideOnDangerousRoutes && StillThreatened())
            || (ninjaHide.IsStealthed && !ninjaHide.TryEndStealthForTravel(StillThreatened)));

    public void Clear()
    {
        Required = false;
        route.Reset();
    }

    private void Update(float enter, float exit) =>
        Required = route.UpdateRequired(
            objects,
            player.Position,
            Required,
            ninjaHide.IsMounted,
            config.KnowledgeHideOffset,
            enter,
            exit);
}
