using BOCCHI.Automator.Data;
using BOCCHI.Automator.Services;
using BOCCHI.Buff.Services;
using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Services;
using BOCCHI.Common.UI;
using BOCCHI.MobFarmer.Services;
using BOCCHI.Treasure;
using BOCCHI.Treasure.Services;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using Genesis;
using Ocelot.Extensions;
using Ocelot.Services.Translation;
using Ocelot.Windows;
using System.Numerics;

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
    IAutomatorContext context,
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

    private sealed record ModeAction(
        string Label,
        string StartLabel,
        string StopLabel,
        bool Running,
        Action Toggle,
        string? Hint = null,
        string? Blocked = null,
        bool StopHere = false);

    public void Render(bool minimized, MainWindowSection selected)
    {
        List<Mode> modes = RunningModes();
        Mode? main = modes.FirstOrDefault();
        float right = ImGui.GetCursorScreenPos().X + Widgets.Available - (minimized ? 0f : Widgets.ThemeDotsWidth + ImGui.GetStyle().ItemSpacing.X);
        Widgets.Title(
            main?.Label ?? translator.T(".status.idle"),
            main == null ? Theme.Colors.Muted : main.Paused ? BocchiUi.Warn : Theme.Colors.Accent.Main);
        if (main != null)
        {
            SameLineIfFits(ButtonWidth(translator.T(".status.stop")), right);
            DrawStop(main);
        }
        else if (minimized)
        {
            SameLineIfFits(ButtonWidth(translator.T(Actions(selected)[0].StartLabel)), right);
            DrawStart(selected);
        }

        if (!minimized && uiConfig.ShowBuffSection)
        {
            SameLineIfFits(ButtonWidth(BuffLabel), right);
            DrawBuffAction();
        }

        if (main != null)
        {
            DrawStatus(modes, main, minimized);
        }
    }

    // Returns where the buttons start.
    public float RenderActions(MainWindowSection section, Vector2 pos, Vector2 size)
    {
        float gap = 4f * ImGuiHelpers.GlobalScale;
        List<ModeAction> actions = Actions(section).Where(a => !a.Running || a.StopHere).ToList();
        float left = pos.X + size.X - gap - actions.Sum(a => ButtonWidth(Label(a)) + gap) + gap;
        float start = left;
        foreach (ModeAction action in actions)
        {
            ImGui.SetCursorScreenPos(new Vector2(left, pos.Y + ((size.Y - ImGui.GetFrameHeight()) / 2f)));
            string label = Label(action);
            left += ButtonWidth(label) + gap;
            bool blocked = !action.Running && action.Blocked != null;
            using (ImRaii.Disabled(blocked))
            {
                string id = $"{label}##{action.Label}";
                if (action.Running ? Widgets.DangerButton(id) : ImGui.Button(id))
                {
                    action.Toggle();
                }
            }

            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            {
                ImGui.SetTooltip(Tooltip(action, blocked));
            }
        }

        return start;
    }

    private string Label(ModeAction action) => translator.T(action.Running ? ".status.stop" : action.Label);

    private static float ButtonWidth(string label) => ImGui.CalcTextSize(label).X + (ImGui.GetStyle().FramePadding.X * 2f);

    private string Tooltip(ModeAction action, bool blocked)
    {
        if (blocked)
        {
            return translator.T(action.Blocked!);
        }

        if (action.Running)
        {
            return translator.T(action.StopLabel);
        }

        return action.Hint is { } hint
            ? $"{translator.T(action.StartLabel)}\n{translator.T(hint)}"
            : translator.T(action.StartLabel);
    }

    private IReadOnlyList<ModeAction> Actions(MainWindowSection section) => section switch
    {
        MainWindowSection.Completionist => [CompletionistAction()],
        MainWindowSection.PotsTreasure =>
        [
            new ModeAction(
                ".automation.pots_treasure.with_treasure",
                ".automation.pots_treasure.start",
                ".automation.pots_treasure.stop",
                PotsTreasureActive && !PotsTreasure.HuntsCarrots,
                () => TogglePots(false)),
            new ModeAction(
                ".automation.pots_treasure.with_carrots",
                ".automation.pots_treasure.start_carrots",
                ".automation.pots_treasure.stop",
                PotsTreasureActive && PotsTreasure.HuntsCarrots,
                () => TogglePots(true),
                ".automation.pots_treasure.start_carrots_tooltip"),
        ],
        MainWindowSection.Treasure =>
        [
            new ModeAction(
                ".status.treasure_hunt",
                ".treasure.start_hunt",
                ".treasure.stop_hunt",
                StandaloneTreasureHuntActive && !hunter.ManagedByMobFarmer,
                hunter.Toggle,
                ".treasure.start_hunt_tooltip",
                ManagedHunt() ?? (carrotHunter.Running ? ".treasure.managed_by_carrot" : TravelBlocked(hunter.IsTravelAvailable, hunter.IsTravelReady)),
                HuntHidden),
            new ModeAction(
                ".status.carrot_hunt",
                ".treasure.start_carrot_hunt",
                ".treasure.stop_carrot_hunt",
                CarrotHuntActive,
                carrotHunter.Toggle,
                ".treasure.carrot_hunt_description",
                ManagedHunt() ?? (hunter.Running ? ".treasure.hunt_running" : TravelBlocked(carrotHunter.IsTravelAvailable, carrotHunter.IsTravelReady))),
        ],
        MainWindowSection.MobFarmer =>
        [
            new ModeAction(
                ".status.mob_farmer",
                ".automation.mob_farmer.start",
                ".automation.mob_farmer.stop",
                MobFarmerActive,
                Farmer.Toggle),
        ],
        _ =>
        [
            new ModeAction(
                ".sections.automation_normal",
                ".automation.automator.enable",
                ".automation.automator.disable",
                IllegalModeActive,
                Automator.Toggle),
            CompletionistAction(),
        ],
    };

    private ModeAction CompletionistAction() => new(
        ".sections.completionist",
        ".completionist.enable",
        ".completionist.disable",
        CompletionistActive,
        Automator.ToggleCompletionist);

    // Toggle stops whichever variant runs, so switching needs a second call.
    private void TogglePots(bool carrots)
    {
        bool switching = PotsTreasureActive && PotsTreasure.HuntsCarrots != carrots;
        PotsTreasure.Toggle(carrots);
        if (switching)
        {
            PotsTreasure.Toggle(carrots);
        }
    }

    private bool HuntHidden => hunter.Paused && (hunter.ManagedByIllegalModeFiller || hunter.ManagedByMobFarmer);

    private string? ManagedHunt() =>
        hunter.ManagedByPotsTreasure ? ".treasure.managed_by_pots"
        : hunter.ManagedByMobFarmer ? ".treasure.managed_by_mob_farmer"
        : null;

    private static string? TravelBlocked(bool available, bool ready) =>
        !available ? ".treasure.requires_travel" : ready ? null : ".treasure.waiting_navmesh";

    private void DrawStop(Mode mode)
    {
        if (Widgets.DangerButton($"{translator.T(".status.stop")}##{mode.StopLabel}"))
        {
            mode.Stop();
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(translator.T(mode.StopLabel));
        }
    }

    private void DrawStatus(List<Mode> modes, Mode main, bool minimized)
    {
        if (context.StartedBy is { } plugin)
        {
            ImGui.TextColored(Theme.Colors.Accent.Main, translator.T(".status.started_by", ("plugin", plugin)));
        }

        bool showGoal = IllegalModeActive
                        || CompletionistActive
                        || (PotsTreasureActive && PotsTreasure.Phase == PotsTreasurePhase.DoingPots);
        if (showGoal && memory.TryRemember<GoalMemory>(out GoalMemory goal))
        {
            ImGui.TextUnformatted(GoalFormatHelper.Describe(goal.Goal, translator, data));
        }

        foreach (Mode mode in modes)
        {
            if (mode == main && string.IsNullOrEmpty(mode.Detail))
            {
                continue;
            }

            string text = string.IsNullOrEmpty(mode.Detail) ? mode.Label
                : mode == main ? mode.Detail
                : $"{mode.Label}: {mode.Detail}";
            if (mode != main)
            {
                ImGui.AlignTextToFramePadding();
            }

            ImGui.TextColored(mode.Paused ? BocchiUi.Warn : Theme.Colors.Text, text);
            if (!minimized && ImGui.IsItemClicked())
            {
                ExpandSectionRequest = mode.Section;
            }

            if (!minimized && ImGui.IsItemHovered())
            {
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                ImGui.SetTooltip(translator.T(".status.click_section"));
            }

            if (mode != main)
            {
                ImGui.SameLine();
                DrawStop(mode);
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
        ModeAction action = Actions(section)[0];
        using (ImRaii.Disabled(action.Blocked != null))
        {
            if (ImGui.Button(translator.T(action.StartLabel)))
            {
                action.Toggle();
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

        if (StandaloneTreasureHuntActive && !HuntHidden)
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

    // ImGui never wraps SameLine, so the last button clipped at the card edge.
    private static void SameLineIfFits(float width, float right)
    {
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        if (ImGui.GetItemRectMax().X + spacing + width <= right)
        {
            ImGui.SameLine(0f, spacing);
        }
    }

    private string BuffLabel => translator.T(buffRunner.IsRunning ? ".buffs.stop_button" : ".buffs.apply_button");

    private void DrawBuffAction()
    {
        bool canStart = buffRunner.CanStart;
        bool running = buffRunner.IsRunning;
        using (ImRaii.Disabled(!canStart && !running))
        {
            if (ImGui.Button(BuffLabel))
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
            ImGui.TextColored(BocchiUi.Warn, translator.T(".buffs.applying"));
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
