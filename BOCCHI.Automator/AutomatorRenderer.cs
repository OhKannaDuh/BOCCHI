using BOCCHI.Automator.Data;
using BOCCHI.Automator.Services;
using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using BOCCHI.Common.UI;
using BOCCHI.Treasure.Services;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Ocelot.Services.Translation;
using Ocelot.UI;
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
        BocchiUi.DrawIntro(translator.T(".automation.automator.description"));

        if (ImGui.Button(Automator.Enabled
            ? translator.T(".automation.automator.disable")
            : translator.T(".automation.automator.enable")))
        {
            Automator.Toggle();
        }


        bool inOccult = zones.GetZone().IsOccultCrescentZone();
        if (!Automator.Enabled && !HasDetails() && !inOccult)
        {
            return;
        }

        ImGui.Spacing();

        PotTimerUi.Draw(potCycle, zones, data, translator);
        ImGui.Spacing();

        if (Automator.Enabled)
        {
            Automator.Render();
            if (WhyIdle() is { } why)
            {
                BocchiUi.DrawStatusChip(translator.T($".automation.automator.why.{why}"), BocchiUi.StatusChipKind.Warn);
            }
        }

        if (memory.TryRemember<GoalMemory>(out GoalMemory goalMemory))
        {
            BocchiUi.LabelledValue(
                translator.T(".status.goal"),
                GoalFormatHelper.Describe(goalMemory.Goal, translator, data));
        }

        if (memory.TryRemember<PotChestFarmMemory>(out PotChestFarmMemory potFarm))
        {
            BocchiUi.LabelledValue(
                translator.T(".automation.automator.pot_chest_farm"),
                GoalFormatHelper.FateName(data, potFarm.FateId.Value));
            BocchiUi.LabelledValue(
                translator.T(".automation.automator.chests_remaining"),
                $"{potFarm.RemainingChests}/{potFarm.TotalChests}");
            if (potFarm.TotalChests > 0)
            {
                float cleared = 1f - (potFarm.RemainingChests / (float)potFarm.TotalChests);
                BocchiUi.DrawPercentBar(
                    cleared,
                    Math.Min(220f, ImGui.GetContentRegionAvail().X),
                    $"{potFarm.RemainingChests}/{potFarm.TotalChests}");
            }
        }

        if (memory.TryRemember<GoalPathStepMemory>(out GoalPathStepMemory goalPathStepMemory)
            && goalPathStepMemory.PathSteps.Count > 0)
        {
            List<string> steps = goalPathStepMemory.PathSteps.Select(step => DescribePathStep(step)).ToList();
            ImGui.TextColored(BocchiUi.Header, translator.T(".status.route"));
            ImGui.SameLine(0f, 8f);
            ImGui.TextColored(OcelotTheme.GoldBright, steps[0]);
            if (steps.Count > 1)
            {
                ImGui.SameLine(0f, 8f);
                BocchiUi.MutedText("→  " + string.Join("  →  ", steps.Skip(1)));
            }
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

    private bool HasDetails() =>
        Automator.Enabled
        || memory.TryRemember<GoalMemory>(out GoalMemory _)
        || memory.TryRemember<PotChestFarmMemory>(out PotChestFarmMemory _)
        || memory.TryRemember<GoalPathStepMemory>(out GoalPathStepMemory _);

    private string DescribePathStep(IPathStep step) => step.PathStepData switch
    {
        Pathfind => translator.T(".status.path_step_walk"),
        Return => translator.T(".status.path_step_return"),
        _ => step.Describe()
    };
}
