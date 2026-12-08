using BOCCHI.Common.Config;
using BOCCHI.Common.Data.SupportJobs;
using BOCCHI.Common.Services;
using Dalamud.Plugin.Services;
using Ocelot.Ipc.RotationSolverReborn;
using Ocelot.Rotation.Services;
using Ocelot.Services.PlayerState;
using Ocelot.Services.PluginStatus;
using Ocelot.Services.Translation;

namespace BOCCHI.MobFarmer.Services;

public sealed class FarmerCombatController(
    ICombatRotationSession session,
    AutomatorConfig automatorConfig,
    UIConfig uiConfig,
    IPlayer player,
    IChatGui chat,
    IPluginStatus pluginStatus,
    IRotationSolverRebornIpc rsr,
    ISupportJobFactory supportJobs,
    ITranslator<FarmerCombatController> translator
) : IFarmerCombatController
{
    private DateTime nextPrepareRetryUtc;

    public void Prepare()
    {
        session.OverwriteBossModPresets = automatorConfig.UpdateBossModPresetsAutomatically;
        session.MovementSettings = BossModMovement.From(automatorConfig, player.IsMelee(), player.GetClassJob()?.RowId);
        if (!automatorConfig.CombatAutorotation.UsesCombatAutomation()
            || !CombatAutorotationSetup.ValidatePlugins(
                automatorConfig.CombatAutorotation,
                pluginStatus,
                rsr,
                (key, args) => CombatAutorotationSetup.PrintError(chat, uiConfig, translator, key, args)))
        {
            session.Teardown();
            return;
        }

        session.Prepare(CombatAutorotationSetup.ToRecipe(automatorConfig));
        session.Disable();
    }

    // Plugin collections load BOCCHI before the combat plugin; without a retry the whole run had no rotation.
    public bool RetryPrepare()
    {
        if (IsActive
            || !automatorConfig.CombatAutorotation.UsesCombatAutomation()
            || DateTime.UtcNow < nextPrepareRetryUtc)
        {
            return false;
        }

        nextPrepareRetryUtc = DateTime.UtcNow.AddSeconds(2);
        if (!CombatAutorotationSetup.ValidatePlugins(automatorConfig.CombatAutorotation, pluginStatus, rsr, (_, _) => { }))
        {
            return false;
        }

        session.Prepare(CombatAutorotationSetup.ToRecipe(automatorConfig));
        session.Disable();
        return true;
    }

    public void EnableFighting()
    {
        if (!automatorConfig.CombatAutorotation.UsesCombatAutomation())
        {
            session.Teardown();
            return;
        }

        session.Enable(CombatActivity.MobFarm);
    }

    public void Disable() => session.Disable();

    public bool IsActive => session.ActiveRecipe.IsActive;

    public void Tick()
    {
        session.OverwriteBossModPresets = automatorConfig.UpdateBossModPresetsAutomatically;
        session.MovementSettings = BossModMovement.From(automatorConfig, player.IsMelee(), player.GetClassJob()?.RowId);
        session.Tick(supportJobs.TryGetCurrent(out SupportJob current) ? current.Id.RowId() : null);
    }

    public void Teardown() => session.Teardown();
}
