using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.UI;
using BOCCHI.Treasure;
using BOCCHI.UI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Genesis;
using Microsoft.Extensions.DependencyInjection;
using Ocelot.Config;
using Ocelot.Ipc.BossMod;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Rotation.Services;
using Ocelot.Services.PluginStatus;
using Ocelot.Services.Translation;
using Ocelot.Services.WindowManager;
using Ocelot.UI;
using Ocelot.Windows;
using System.Numerics;

namespace BOCCHI.Renderers;

public class MainRenderer
(
    IServiceProvider services,
    IZoneProvider zones,
    IPotCycleTracker potCycle,
    OperationalStatusBar statusBar,
    IConfigWindow configWindow,
    IMappingTheRealmIpc mtr,
    IPluginStatus pluginStatus,
    AutomatorConfig automatorConfig,
    MobFarmerConfig mobFarmerConfig,
    IConfigRenderer configRenderer,
    IConfigSaver configSaver,
    ITranslator<MainWindow> translator
) : IMainRenderer
{
    private static readonly (MainWindowSection Section, string ConfigGroup, FontAwesomeIcon Icon)[] Cards =
    [
        (MainWindowSection.Automation, "automation", FontAwesomeIcon.Skull),
        (MainWindowSection.PotsTreasure, "treasure", FontAwesomeIcon.MortarPestle),
        (MainWindowSection.Treasure, "treasure", FontAwesomeIcon.Gem),
        (MainWindowSection.MobFarmer, "mob_farmer", FontAwesomeIcon.Crosshairs),
    ];

    private IEnumerable<IDynamicRenderer>? renderers;

    private readonly HashSet<MainWindowSection> activeSections = [];

    private bool showCompletionist;

    private MainWindowSection selected = MainWindowSection.Automation;

    public string? ConfigGroup { get; private set; }

    public bool Minimized { get; set; }

    private List<IDynamicRenderer> OrderedRenderers =>
        (renderers ??= services.GetServices<IDynamicRenderer>())
        .Where(r => r.ShouldRender())
        .OrderBy(r => r.Section)
        .ThenBy(r => r.Order)
        .ToList();

    public void Render()
    {
        ConfigGroup = null;
        if (!Minimized)
        {
            DrawThemeDots();
        }

        if (!zones.GetZone().IsOccultCrescentZone())
        {
            BocchiUi.DrawStatusChip(translator.T(".unsupported_zone"), BocchiUi.StatusChipKind.Warn);
            return;
        }

        bool completionist = selected == MainWindowSection.Automation && showCompletionist;
        statusBar.Render(Minimized, completionist ? MainWindowSection.Completionist : selected);
        FollowRunningMode();
        ConfigGroup = Cards.First(c => c.Section == selected).ConfigGroup;
        if (Minimized)
        {
            return;
        }

        using var body = ImRaii.Child("##bocchi_body", new Vector2(0, -1), false);
        if (!body.Success)
        {
            return;
        }

        List<IDynamicRenderer> all = OrderedRenderers;
        DrawCards(all.Where(r => r.Section == MainWindowSection.Trackers).ToList());

        if (OcelotWidgets.SectionHeader(GetSectionTitle(MainWindowSection.World), "world"))
        {
            DrawPanels(all.Where(r => r.Section == MainWindowSection.World));
        }

        if (OcelotWidgets.SectionHeader(GetSectionTitle(selected), $"details_{selected}"))
        {
            DrawDetails(all);
        }

        DrawQuickSettings(selected);
    }

    private void DrawThemeDots()
    {
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Widgets.Available - Widgets.ThemeDotsWidth);
        if (Widgets.ThemeDots(choice => translator.T($".themes.{choice.ToString().ToLowerInvariant()}")))
        {
            configSaver.Save();
        }
    }

    private void DrawCards(List<IDynamicRenderer> trackers)
    {
        float width = (ImGui.GetContentRegionAvail().X - Widgets.CardGap) / 2f;
        for (int i = 0; i < Cards.Length; i += 2)
        {
            Widgets.CardRow($"cards{i}", Card(Cards[i]), Card(Cards[i + 1]));
        }

        (float, bool, Action) Card((MainWindowSection Section, string ConfigGroup, FontAwesomeIcon Icon) card) =>
            (width, card.Section == selected, () => DrawCard(card.Section, card.Icon, width - (Widgets.CardPadding * 2f), trackers));
    }

    private void DrawCard(MainWindowSection section, FontAwesomeIcon icon, float width, List<IDynamicRenderer> trackers)
    {
        float right = ImGui.GetCursorScreenPos().X + width;
        List<IDynamicRenderer> shown = section switch
        {
            MainWindowSection.Automation => trackers.Where(t => t is not ActiveTreasureTrackerRenderer).ToList(),
            MainWindowSection.Treasure => trackers.Where(t => t is ActiveTreasureTrackerRenderer).ToList(),
            _ => [],
        };

        string? summary = section switch
        {
            MainWindowSection.PotsTreasure => PotTimerUi.FormatCompact(potCycle, zones, translator),
            MainWindowSection.MobFarmer => $"{translator.T(".automation.mob_farmer.selected_mobs")}: {mobFarmerConfig.Mobs.Count}",
            _ => string.Join("  ·  ", shown.Select(t => t.CompactText).Where(t => !string.IsNullOrEmpty(t))),
        };

        ImGui.BeginGroup();
        Widgets.IconTile(icon, ImGui.GetTextLineHeight() * 2f, section == selected);
        ImGui.SameLine(0f, 8f);
        ImGui.BeginGroup();
        ImGui.TextUnformatted(GetSectionTitle(section));
        if (!string.IsNullOrEmpty(summary))
        {
            BocchiUi.MutedText(summary);
        }

        ImGui.EndGroup();
        ImGui.Dummy(new Vector2(width, 0f));
        ImGui.EndGroup();

        if (ImGui.IsItemClicked() && section != selected)
        {
            Select(section == MainWindowSection.Automation && statusBar.CompletionistActive ? MainWindowSection.Completionist : section);
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            DrawCardTooltip(shown);
        }

        statusBar.RenderActions(section, right);
    }

    private void DrawCardTooltip(List<IDynamicRenderer> trackers)
    {
        using var tooltip = ImRaii.Tooltip();
        BocchiUi.MutedText(translator.T(".status.click_section"));
        if (trackers.Count == 0)
        {
            return;
        }

        ImGui.Dummy(new Vector2(ImGui.GetFontSize() * 16f, 0f));
        foreach (IDynamicRenderer tracker in trackers)
        {
            tracker.Render();
            ImGui.Spacing();
        }
    }

    private void FollowRunningMode()
    {
        if (statusBar.ExpandSectionRequest is { } request)
        {
            statusBar.ConsumeExpandRequest();
            Select(request);
        }

        Follow(MainWindowSection.Completionist, statusBar.CompletionistActive);
        Follow(MainWindowSection.Automation, statusBar.IllegalModeActive && !statusBar.CompletionistActive);
        Follow(MainWindowSection.PotsTreasure, statusBar.PotsTreasureActive);
        Follow(MainWindowSection.MobFarmer, statusBar.MobFarmerActive);
        bool wasHunting = activeSections.Contains(MainWindowSection.Treasure);
        Follow(MainWindowSection.Treasure, statusBar.HuntMoving);
        if (wasHunting && !statusBar.HuntMoving && statusBar.IllegalModeActive)
        {
            Select(statusBar.CompletionistActive ? MainWindowSection.Completionist : MainWindowSection.Automation);
        }
    }

    private void Follow(MainWindowSection section, bool active)
    {
        if (!active)
        {
            activeSections.Remove(section);
            return;
        }

        if (activeSections.Add(section))
        {
            Select(section);
        }
    }

    private void Select(MainWindowSection section)
    {
        if (section is MainWindowSection.Automation or MainWindowSection.Completionist)
        {
            showCompletionist = section == MainWindowSection.Completionist;
        }

        selected = section == MainWindowSection.Completionist ? MainWindowSection.Automation : section;
    }

    private void DrawDetails(List<IDynamicRenderer> all)
    {
        MainWindowSection shown = selected;
        if (selected == MainWindowSection.Automation)
        {
            if (KindButton(translator.T(".sections.automation_normal"), !showCompletionist))
            {
                showCompletionist = false;
            }

            ImGui.SameLine(0f, 4f);
            if (KindButton(GetSectionTitle(MainWindowSection.Completionist), showCompletionist))
            {
                showCompletionist = true;
            }

            shown = showCompletionist ? MainWindowSection.Completionist : MainWindowSection.Automation;
            ImGui.Spacing();
        }

        DrawMissingPlugin(selected);
        DrawPanels(all.Where(r => r.Section == shown));
    }

    private static bool KindButton(string label, bool active) =>
        Widgets.ChoiceButton($"{label}##automation_kind", active, active ? Theme.Colors.Accent.Bright : Theme.Colors.Muted);

    private static void DrawPanels(IEnumerable<IDynamicRenderer> panels)
    {
        foreach (IDynamicRenderer renderer in panels)
        {
            if (renderer.SubsectionTitle is { } title)
            {
                BocchiUi.SectionTitle(title);
            }

            using var id = ImRaii.PushId($"{renderer.Section}_{renderer.GetType().Name}");
            using (Widgets.Card())
            {
                renderer.Render();
            }
        }
    }

    private void DrawQuickSettings(MainWindowSection tab)
    {
        if (!QuickSettings.Tabs.TryGetValue(tab, out (Type Config, string Property)[]? fields)
            || !OcelotWidgets.SectionHeader(translator.T(".quick_settings"), $"quick_settings_{tab}"))
        {
            return;
        }

        using var id = ImRaii.PushId($"quick_settings_{tab}");
        using var card = Widgets.Card();
        foreach ((Type configType, string property) in fields)
        {
            if (services.GetService(configType) is IAutoConfig config)
            {
                configRenderer.RenderField(config, property);
            }
        }
    }

    private void DrawMissingPlugin(MainWindowSection tab)
    {
        if (pluginStatus.IsLoaded(BossModIpc.RebornPlugin))
        {
            BocchiUi.WarnWrapped(translator.T(".automation.combat_setup.reborn_loaded"));
            ImGui.Spacing();
            return;
        }

        if (MissingPlugin(tab) is not { } missing)
        {
            return;
        }

        BocchiUi.DrawStatusChip(string.Format(translator.T(".status.plugin_missing"), missing), BocchiUi.StatusChipKind.Warn);
        ImGui.SameLine(0f, 8f);
        if (ImGui.SmallButton(translator.T(".status.open_dependencies")))
        {
            configWindow.OpenGroup("dependencies");
        }

        ImGui.Spacing();
    }

    private string? MissingPlugin(MainWindowSection tab)
    {
        if (!mtr.IsAvailable)
        {
            return "MappingTheRealm";
        }

        if (tab is not (MainWindowSection.Automation or MainWindowSection.MobFarmer))
        {
            return null;
        }

        return automatorConfig.CombatAutorotation switch
        {
            CombatAutorotation.WrathCombo when !pluginStatus.IsLoaded(JobRotationBackendKeys.Wrath) => "Wrath Combo",
            CombatAutorotation.BossMod when !pluginStatus.IsLoaded(JobRotationBackendKeys.BossMod) => "BossMod",
            _ => null,
        };
    }

    private string GetSectionTitle(MainWindowSection section) =>
        translator.T($".sections.{section.ToString().ToLowerInvariant()}");
}
