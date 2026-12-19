using Dalamud.Plugin.Services;
using Ocelot.Ipc.BossMod;
using Ocelot.Rotation.Services;
using Ocelot.Services.PluginStatus;
using Ocelot.Services.Translation;

namespace BOCCHI.Common.Config;

public static class CombatAutorotationSetup
{
    public static CombatRotationRecipe ToRecipe(AutomatorConfig config) => config.CombatAutorotation switch
    {
        CombatAutorotation.WrathCombo => new(
            JobRotationBackendKind.Wrath,
            CombatAiKind.MiscAi,
            ManualTargeting: true,
            DisabledOccultOptions: [.. config.DisabledWrathOccultOptions]),
        CombatAutorotation.BossMod => new(JobRotationBackendKind.BossMod, CombatAiKind.None),
        _ => CombatRotationRecipe.None,
    };

    public static bool ValidatePlugins(
        CombatAutorotation value,
        IPluginStatus pluginStatus,
        Action<string, (string key, object value)[]> printError)
    {
        if (pluginStatus.IsLoaded(BossModIpc.RebornPlugin))
        {
            printError("reborn_loaded", []);
            return false;
        }

        switch (value)
        {
            case CombatAutorotation.WrathCombo:
                if (!pluginStatus.IsLoaded(JobRotationBackendKeys.Wrath))
                {
                    printError("needs_plugin", [("plugin", "Wrath Combo")]);
                    return false;
                }

                WarnIfBossModMissing(pluginStatus, printError);
                return true;

            case CombatAutorotation.BossMod:
                if (!pluginStatus.IsLoaded(JobRotationBackendKeys.BossMod))
                {
                    printError("needs_plugin", [("plugin", "BossMod")]);
                    return false;
                }

                return true;

            default:
                return false;
        }
    }

    public static void PrintError(IChatGui chat, UIConfig ui, ITranslator translator, string key, (string key, object value)[] args) =>
        BocchiChat.PrintError(chat, ui, translator.T($"windows.main.automation.combat_setup.{key}", args));

    private static void WarnIfBossModMissing(IPluginStatus pluginStatus, Action<string, (string key, object value)[]> printError)
    {
        if (!pluginStatus.IsLoaded(JobRotationBackendKeys.BossMod))
        {
            printError("no_boss_mod", []);
        }
    }
}
