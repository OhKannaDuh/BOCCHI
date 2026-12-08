using BOCCHI.Automator.Data;
using BOCCHI.Automator.Services;
using BOCCHI.Buff.Services;
using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using BOCCHI.Common.UI;
using BOCCHI.MobFarmer.Data;
using BOCCHI.MobFarmer.Services;
using BOCCHI.Treasure;
using BOCCHI.Treasure.Services;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using Ocelot.Extensions;
using Ocelot.Services.Translation;
using Ocelot.UI;
using Ocelot.Windows;

namespace BOCCHI.UI;

public class OperationalStatusBar
(
    Func<IAutomator> automatorFactory,
    Func<IPotsTreasureMode> potsTreasureFactory,
    Func<IMobFarmer> farmerFactory,
    ITreasureHunter hunter,
    ICarrotHunter carrotHunter,
    IBuffRunner buffRunner,
    UIConfig uiConfig,
    IAutomatorMemory memory,
    IPotCycleTracker potCycle,
    IZoneProvider zones,
    IDataManager data,
    ITranslator<MainWindow> translator
)
{
    private IAutomator? automator;

    private IPotsTreasureMode? potsTreasure;

    private IMobFarmer? farmer;

    private IAutomator Automator => automator ??= automatorFactory();

    private IPotsTreasureMode PotsTreasure => potsTreasure ??= potsTreasureFactory();

    private IMobFarmer Farmer => farmer ??= farmerFactory();

    public MainWindowSection? ExpandSectionRequest { get; private set; }

    public void ConsumeExpandRequest() => ExpandSectionRequest = null;

    public bool IllegalModeActive => Automator.Enabled;

    public bool CompletionistActive => Automator.IsCompletionist;

    public bool PotsTreasureActive => PotsTreasure.Running;

    public bool MobFarmerActive => Farmer.Running;

    public bool StandaloneTreasureHuntActive => hunter.Running && !hunter.ManagedByPotsTreasure;

    public bool CarrotHuntActive => carrotHunter.Running && !PotsTreasureActive;

    public bool HuntMoving => (StandaloneTreasureHuntActive && !hunter.Paused) || (CarrotHuntActive && !carrotHunter.Paused);

    private sealed record Mode(
        string Label,
        string? Detail,
        MainWindowSection Section,
        string StopLabel,
        Action Stop,
        bool Paused = false);

    public void Render(bool minimized, MainWindowSection openTab)
    {
        List<Mode> modes = RunningModes();
        Mode? main = modes.FirstOrDefault();
        OcelotWidgets.TitleBarPill(
            translator.T(".title"),
            main?.Label ?? translator.T(".status.idle"),
            main == null ? BocchiUi.Muted : main.Paused ? BocchiUi.Warn : BocchiUi.Good);

        if (main != null)
        {
            DrawStatusCard(modes, main, minimized);
        }
        else if (minimized)
        {
            DrawStart(openTab);
        }
    }

    public void RenderActions()
    {
        bool drawn = uiConfig.ShowBuffSection;
        if (drawn)
        {
            DrawBuffAction();
        }

        if (PotTimerUi.FormatCompact(potCycle, zones, translator) is { } pots)
        {
            if (drawn)
            {
                SameLineIfFits(ChipWidth(pots), 10f);
            }

            BocchiUi.DrawStatusChip(pots, BocchiUi.StatusChipKind.Muted);
        }
    }

    private void DrawStatusCard(List<Mode> modes, Mode main, bool minimized)
    {
        if (!BocchiUi.BeginPanel("status"))
        {
            return;
        }

        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - BocchiUi.PanelPadX);

        bool showGoal = IllegalModeActive
                        || CompletionistActive
                        || (PotsTreasureActive && PotsTreasure.Phase == PotsTreasurePhase.DoingPots);
        if (showGoal && memory.TryRemember<GoalMemory>(out GoalMemory goal))
        {
            ImGui.TextUnformatted(GoalFormatHelper.Describe(goal.Goal, translator, data));
        }

        foreach (Mode mode in modes)
        {
            string text = string.IsNullOrEmpty(mode.Detail) ? mode.Label
                : mode == main ? mode.Detail
                : $"{mode.Label}: {mode.Detail}";
            ImGui.TextColored(mode.Paused ? BocchiUi.Warn : OcelotTheme.GoldBright, text);
            if (minimized)
            {
                continue;
            }

            if (ImGui.IsItemClicked())
            {
                ExpandSectionRequest = mode.Section;
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                ImGui.SetTooltip(translator.T(".status.click_section"));
            }
        }

        if (Automator.SuspendedForShopping && !IllegalModeActive && !CompletionistActive)
        {
            ImGui.TextColored(BocchiUi.Warn, translator.T(".status.shopping_paused"));
        }

        if (showGoal)
        {
            DrawRouteAndChests();
        }

        ImGui.PopTextWrapPos();
        ImGui.Spacing();
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Stop, translator.T(main.StopLabel)))
        {
            main.Stop();
        }

        BocchiUi.EndPanel();
    }

    private void DrawRouteAndChests()
    {
        if (memory.TryRemember<GoalPathStepMemory>(out GoalPathStepMemory path) && path.PathSteps.Count > 0)
        {
            BocchiUi.MutedText(string.Join("  →  ", path.PathSteps.Select(DescribePathStep)));
        }

        if (memory.TryRemember<PotChestFarmMemory>(out PotChestFarmMemory potFarm))
        {
            BocchiUi.MutedText($"{translator.T(".status.chests")}: {GoalFormatHelper.FateName(data, potFarm.FateId.Value)}");
            if (potFarm.TotalChests > 0)
            {
                BocchiUi.DrawPercentBar(
                    1f - (potFarm.RemainingChests / (float)potFarm.TotalChests),
                    Math.Min(220f, ImGui.GetContentRegionAvail().X),
                    $"{potFarm.RemainingChests}/{potFarm.TotalChests}");
            }
        }
    }

    private string DescribePathStep(IPathStep step) => step.PathStepData switch
    {
        Pathfind => translator.T(".status.path_step_walk"),
        Return => translator.T(".status.path_step_return"),
        _ => step.Describe(),
    };

    private void DrawStart(MainWindowSection section)
    {
        (string label, Action start) = section switch
        {
            MainWindowSection.Completionist => (".completionist.enable", Automator.ToggleCompletionist),
            MainWindowSection.PotsTreasure => (".automation.pots_treasure.start", () => PotsTreasure.Toggle()),
            MainWindowSection.MobFarmer => (".automation.mob_farmer.start", Farmer.Toggle),
            MainWindowSection.Treasure => (".treasure.start_hunt", hunter.Toggle),
            _ => (".automation.automator.enable", (Action)Automator.Toggle),
        };

        bool ready = section != MainWindowSection.Treasure || (hunter.IsVnavAvailable && hunter.IsVnavReady);
        using (ImRaii.Disabled(!ready))
        {
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Play, translator.T(label)))
            {
                start();
            }
        }
    }

    private List<Mode> RunningModes()
    {
        List<Mode> modes = [];
        if (IllegalModeActive)
        {
            modes.Add(new Mode(
                translator.T(".status.automator"),
                IllegalModeDetail(),
                MainWindowSection.Automation,
                ".automation.automator.disable",
                Automator.Toggle));
        }

        if (CompletionistActive)
        {
            modes.Add(new Mode(
                translator.T(".status.completionist"),
                IllegalModeDetail(),
                MainWindowSection.Completionist,
                ".completionist.disable",
                Automator.ToggleCompletionist));
        }

        if (PotsTreasureActive)
        {
            modes.Add(new Mode(
                translator.T(".status.pots_treasure"),
                PotsTreasureDetail(),
                MainWindowSection.PotsTreasure,
                ".automation.pots_treasure.stop",
                () => PotsTreasure.Toggle(),
                PotsTreasure.Paused));
        }

        if (MobFarmerActive)
        {
            modes.Add(new Mode(
                translator.T(".status.mob_farmer"),
                MobFarmerDetail(),
                MainWindowSection.MobFarmer,
                ".automation.mob_farmer.stop",
                Farmer.Toggle,
                Farmer.Suspended));
        }

        if (StandaloneTreasureHuntActive
            && !(hunter.Paused && (hunter.ManagedByIllegalModeFiller || hunter.ManagedByMobFarmer)))
        {
            modes.Add(new Mode(
                translator.T(".status.treasure_hunt"),
                TreasureHuntStatusUi.FormatProgress(hunter, translator),
                MainWindowSection.Treasure,
                ".treasure.stop_hunt",
                hunter.Toggle,
                hunter.Paused));
        }

        if (CarrotHuntActive)
        {
            modes.Add(new Mode(
                translator.T(".status.carrot_hunt"),
                translator.T($".treasure.carrot_hunt_phases.{carrotHunter.Phase.ToString().ToSnakeCase()}"),
                MainWindowSection.Treasure,
                ".treasure.stop_carrot_hunt",
                carrotHunter.Toggle,
                carrotHunter.Paused));
        }

        return modes;
    }

    private string PotsTreasureDetail()
    {
        if (PotsTreasure.Paused)
        {
            return translator.T(".automation.pots_treasure.paused");
        }

        string phase = translator.T($".automation.pots_treasure.phases.{PotsTreasure.Phase.ToString().ToSnakeCase()}");
        return PotsTreasure.Phase == PotsTreasurePhase.Hunting
               && hunter.Running
               && (hunter.StepCount > 0 || hunter.WaitingForSafeWindow)
            ? $"{phase} · {TreasureHuntStatusUi.FormatProgress(hunter, translator)}"
            : phase;
    }

    private string MobFarmerDetail()
    {
        if (Farmer.Suspended)
        {
            return translator.T($".automation.mob_farmer.yield_reasons.{Farmer.YieldReason.ToString().ToSnakeCase()}");
        }

        string phase = translator.T($"state_machines.farmer_phase.{Farmer.Phase.ToString().ToSnakeCase()}.label");
        return Farmer.CurrentSpotName is { } spot ? $"{phase} · {spot}" : phase;
    }

    // ImGui never wraps SameLine, so the last chips and the buff button clipped at the window edge.
    private static void SameLineIfFits(float width, float spacing)
    {
        float right = ImGui.GetItemRectMax().X + spacing + width;
        float limit = ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X;
        if (right <= limit)
        {
            ImGui.SameLine(0f, spacing);
        }
    }

    private static float ChipWidth(string text) => ImGui.CalcTextSize(text).X + 20f;

    private void DrawBuffAction()
    {
        bool canStart = buffRunner.CanStart;
        bool running = buffRunner.IsRunning;
        string label = running
            ? translator.T(".buffs.stop_button")
            : translator.T(".buffs.apply_button");

        using (ImRaii.Disabled(!canStart && !running))
        {
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Flask, label))
            {
                if (running)
                {
                    buffRunner.Stop();
                }
                else
                {
                    buffRunner.Start();
                }
            }
        }

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            if (running)
            {
                ImGui.SetTooltip(translator.T(".buffs.stop_tooltip"));
            }
            else if (canStart)
            {
                ImGui.SetTooltip(translator.T(".buffs.apply_tooltip"));
            }
            else
            {
                ImGui.SetTooltip(buffRunner.DisabledReason is { } reason
                    ? translator.T($".buffs.disabled.{reason}")
                    : translator.T(".buffs.apply_tooltip"));
            }
        }

        if (running)
        {
            ImGui.SameLine(0f, 8f);
            BocchiUi.DrawStatusChip(translator.T(".buffs.applying"), BocchiUi.StatusChipKind.Warn);
        }
    }

    private string IllegalModeDetail()
    {
        if (Automator.CurrentState is { } state)
        {
            return FormatAutomatorState(state);
        }

        if (Automator.SuspendedForTreasure)
        {
            return translator.T(".status.treasure_hunt");
        }

        return translator.T(Automator.SuspendedForShopping ? ".status.shopping_paused" : ".status.on");
    }

    private string FormatAutomatorState(AutomatorState state) =>
        translator.T($"state_machines.automator.{state.ToString().ToSnakeCase()}.label");
}
