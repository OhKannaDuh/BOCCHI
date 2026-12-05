using BOCCHI.Automator.Data;
using BOCCHI.Automator.Services;
using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using BOCCHI.Common.UI;
using BOCCHI.Treasure.Services;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Ocelot.Services.Translation;
using Ocelot.Windows;

namespace BOCCHI.Automator;

public class AutomatorRenderer
(
    Func<IAutomator> automatorFactory,
    IAutomatorMemory memory,
    AutomatorConfig config,
    ITreasureHunter hunter,
    IPotCycleTracker potCycle,
    IZoneProvider zones,
    IDataManager data,
    ITranslator<MainWindow> translator
) : IDynamicRenderer
{
    private IAutomator? automator;

    private IAutomator Automator => automator ??= automatorFactory();

    public MainWindowSection Section => MainWindowSection.Automation;

    public void Render()
    {
        if (!Automator.Enabled)
        {
            BocchiUi.DrawIntro(translator.T(".automation.automator.description"));
        }

        if (ImGui.Button(Automator.Enabled
            ? translator.T(".automation.automator.disable")
            : translator.T(".automation.automator.enable")))
        {
            Automator.Toggle();
        }

        ImGui.Spacing();
        PotTimerUi.Draw(potCycle, zones, data, translator);

        if (!Automator.Enabled)
        {
            return;
        }

        if (Automator.CurrentState is AutomatorState.Idle or AutomatorState.ApplyingBuffs)
        {
            Automator.Render();
        }

        if (WhyIdle() is { } why)
        {
            BocchiUi.DrawStatusChip(translator.T($".automation.automator.why.{why}"), BocchiUi.StatusChipKind.Warn);
        }
    }

    public bool ShouldRender() => true;

    private string? WhyIdle()
    {
        if (Automator.IsPotsAndTreasure)
        {
            return null;
        }

        if (memory.TryRemember<NavigationInterruptedMemory>(out NavigationInterruptedMemory _))
        {
            return "stop_after_return";
        }

        if (Automator.CurrentState != AutomatorState.Idle
            || memory.TryRemember<GoalMemory>(out GoalMemory _)
            || (hunter.Running && !hunter.Paused))
        {
            return null;
        }

        return config is { ShouldDoFates: false, ShouldDoCriticalEncounters: false, ShouldFarmPotChests: false, ShouldPrepositionToPots: false }
            ? "nothing_allowed"
            : "waiting";
    }
}
