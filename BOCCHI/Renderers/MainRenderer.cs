using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.UI;
using BOCCHI.Treasure;
using BOCCHI.UI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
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
    private static readonly (MainWindowSection Section, string ConfigGroup, FontAwesomeIcon Icon)[] Modes =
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
            BocchiUi.DrawStatusChip(translator.T(".unsupported_zone"), BocchiUi.StatusChipKind.Muted);
            return;
        }

        bool completionist = selected == MainWindowSection.Automation && showCompletionist;
        statusBar.Render(Minimized, completionist ? MainWindowSection.Completionist : selected);
        FollowRunningMode();
        ConfigGroup = Modes.First(c => c.Section == selected).ConfigGroup;
        if (Minimized)
        {
            return;
        }

        List<IDynamicRenderer> all = OrderedRenderers;
        List<IDynamicRenderer> trackers = all.Where(r => r.Section == MainWindowSection.Trackers).ToList();
        List<IDynamicRenderer> rates = trackers.Where(t => t is not ActiveTreasureTrackerRenderer).ToList();
        if (rates.Count > 0)
        {
            Widgets.TextWrapped(CompactText(rates), Theme.Colors.Muted);
            if (ImGui.IsItemHovered())
            {
                DrawTooltip(rates);
            }
        }

        using var body = ImRaii.Child("##bocchi_body", new Vector2(0, -1), false);
        if (!body.Success)
        {
            return;
        }

        Widgets.Section(GetSectionTitle(MainWindowSection.World));
        foreach (IDynamicRenderer renderer in all.Where(r => r.Section == MainWindowSection.World))
        {
            renderer.Render();
        }

        Widgets.Section(translator.T(".sections.modes"));
        DrawModes(trackers.Where(t => t is ActiveTreasureTrackerRenderer).ToList());
        ImGui.Spacing();
        using var id = ImRaii.PushId($"details_{selected}");
        using var card = Widgets.Card();
        DrawDetails(all);
        DrawQuickSettings(selected);
    }

    private void DrawThemeDots()
    {
        Vector2 start = ImGui.GetCursorPos();
        ImGui.SetCursorPosX(start.X + Widgets.Available - Widgets.ThemeDotsWidth);
        if (Widgets.ThemeDots(choice => translator.T($".themes.{choice.ToString().ToLowerInvariant()}")))
        {
            configSaver.Save();
        }

        ImGui.SetCursorPos(start);
    }

    private static string CompactText(List<IDynamicRenderer> trackers) =>
        string.Join("  ·  ", trackers.Select(t => t.CompactText).Where(t => !string.IsNullOrEmpty(t)));

    private void DrawModes(List<IDynamicRenderer> treasure)
    {
        using var spacing = ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, ImGui.GetStyle().ItemSpacing with { Y = 3f * ImGuiHelpers.GlobalScale });
        float nameWidth = Modes.Max(m => ImGui.CalcTextSize(GetSectionTitle(m.Section)).X);
        foreach ((MainWindowSection section, _, FontAwesomeIcon icon) in Modes)
        {
            DrawMode(section, icon, nameWidth, section == MainWindowSection.Treasure ? treasure : []);
        }
    }

    private void DrawMode(MainWindowSection section, FontAwesomeIcon icon, float nameWidth, List<IDynamicRenderer> trackers)
    {
        float scale = ImGuiHelpers.GlobalScale;
        Vector2 pos = ImGui.GetCursorScreenPos();
        Vector2 size = new(Widgets.Available, 34f * scale);
        if (Widgets.ListRow($"##mode_{section}", size.Y, section == selected) && section != selected)
        {
            Select(section == MainWindowSection.Automation && statusBar.CompletionistActive ? MainWindowSection.Completionist : section);
        }

        ImGui.SetItemAllowOverlap();
        if (ImGui.IsItemHovered())
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            DrawTooltip(trackers, translator.T(".status.click_section"));
        }

        Vector2 end = ImGui.GetCursorScreenPos();
        float right = statusBar.RenderActions(section, pos, size);
        string summary = section switch
        {
            MainWindowSection.PotsTreasure => PotTimerUi.FormatCompact(potCycle, zones, translator) ?? "",
            MainWindowSection.MobFarmer => $"{translator.T(".automation.mob_farmer.selected_mobs")}: {mobFarmerConfig.Mobs.Count}",
            _ => CompactText(trackers),
        };

        ImDrawListPtr drawList = ImGui.GetWindowDrawList();
        Vector4 accent = Theme.Colors.Accent.Main;
        float top = pos.Y + ((size.Y - ImGui.GetTextLineHeight()) / 2f);
        float left = pos.X + (38f * scale);
        ImGui.PushClipRect(pos, new Vector2(Math.Max(pos.X, right - (8f * scale)), pos.Y + size.Y), true);
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            string glyph = icon.ToIconString();
            Vector2 center = pos + new Vector2(18f * scale, size.Y / 2f);
            drawList.AddText(center - (ImGui.CalcTextSize(glyph) / 2f), ImGui.GetColorU32(IsRunning(section) ? accent : Theme.Colors.Muted), glyph);
        }

        drawList.AddText(new Vector2(left, top), ImGui.GetColorU32(section == selected ? accent : Theme.Colors.Text), GetSectionTitle(section));
        drawList.AddText(new Vector2(left + nameWidth + (16f * scale), top), ImGui.GetColorU32(Theme.Colors.Muted), summary);
        ImGui.PopClipRect();

        ImGui.SetCursorScreenPos(end);
    }

    private bool IsRunning(MainWindowSection section) => section switch
    {
        MainWindowSection.PotsTreasure => statusBar.PotsTreasureActive,
        MainWindowSection.Treasure => statusBar.StandaloneTreasureHuntActive || statusBar.CarrotHuntActive,
        MainWindowSection.MobFarmer => statusBar.MobFarmerActive,
        _ => statusBar.IllegalModeActive || statusBar.CompletionistActive,
    };

    private static void DrawTooltip(List<IDynamicRenderer> trackers, string? text = null)
    {
        using var tooltip = ImRaii.Tooltip();
        if (text != null)
        {
            BocchiUi.MutedText(text);
        }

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
        foreach (IDynamicRenderer renderer in all.Where(r => r.Section == shown))
        {
            using var id = ImRaii.PushId(renderer.GetType().Name);
            renderer.Render();
        }
    }

    private static bool KindButton(string label, bool active) =>
        Widgets.ChoiceButton($"{label}##automation_kind", active, active ? Theme.Colors.Accent.Bright : Theme.Colors.Muted);

    private void DrawQuickSettings(MainWindowSection tab)
    {
        if (!QuickSettings.Tabs.TryGetValue(tab, out (Type Config, string Property)[]? fields))
        {
            return;
        }

        Widgets.Section(translator.T(".quick_settings"));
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
