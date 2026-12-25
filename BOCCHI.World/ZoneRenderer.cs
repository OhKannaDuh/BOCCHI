using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.Data.CriticalEncounters;
using BOCCHI.Common.Data.EventDrops;
using BOCCHI.Common.Data.Fates;
using BOCCHI.Common.Data.Goals;
using BOCCHI.Common.Data.StateMemory;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using BOCCHI.Common.UI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Genesis;
using Ocelot.Services.Translation;
using Ocelot.Windows;
using System.Numerics;

namespace BOCCHI.World;

public class ZoneRenderer
(
    IFateRepository fates,
    ICriticalEncounterRepository criticalEncounters,
    IPotCycleTracker potCycle,
    IActivityNavigation navigation,
    IAutomatorMemory memory,
    IZoneProvider zones,
    ForkedTowerConfig forkedTowerConfig,
    EventDropIconRenderer eventDrops,
    IDataManager data,
    IClientState client,
    ITranslator<MainWindow> translator
) : IDynamicRenderer
{
    private readonly record struct Row(
        string Id,
        string Name,
        string Kind,
        string State,
        string Left = "",
        float Progress = 0f,
        Vector3? Position = null,
        EventDropInfo Drops = default,
        bool Target = false);

    private static float Scale => ImGuiHelpers.GlobalScale;

    public MainWindowSection Section => MainWindowSection.World;

    public void Render()
    {
        List<Row> rows = Rows();
        float stateWidth = rows.Select(r => ImGui.CalcTextSize(r.State).X).DefaultIfEmpty().Max();
        float kindWidth = rows.Select(r => ImGui.CalcTextSize(r.Kind).X).DefaultIfEmpty().Max();
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, ImGui.GetStyle().ItemSpacing with { Y = 3f * Scale });
        foreach (Row row in rows)
        {
            DrawRow(row, stateWidth, kindWidth);
        }

        ImGui.PopStyleVar();

        if (rows.Count == 0)
        {
            BocchiUi.MutedText(translator.T(".world.none"));
        }

        if (!PotTimerUi.ActiveHere(potCycle, zones)
            && !PotTimerUi.NextPots(potCycle, zones, data, translator).Any(p => p.Here))
        {
            BocchiUi.MutedWrapped(translator.T(".pot_timer.unknown"));
        }
    }

    public bool ShouldRender() => true;

    private List<Row> Rows()
    {
        IZone zone = zones.GetZone();
        GoalType? goal = memory.TryRemember<GoalMemory>(out GoalMemory remembered) ? remembered.Goal.GoalType : null;
        List<CriticalEncounter> encounters = criticalEncounters.SnapshotWithoutForkedTower().ToList();
        List<Row> rows = [];
        if (TowerRow(goal) is { } tower)
        {
            rows.Add(tower);
        }

        rows.AddRange(encounters.Where(CanJoin).Select(e => EncounterRow(e, zone, goal)));
        rows.AddRange(fates.Snapshot().Select(f => FateRow(f, zone, goal)));
        rows.AddRange(encounters.Where(e => !CanJoin(e)).Select(e => EncounterRow(e, zone, goal)));
        rows.AddRange(PotTimerUi.NextPots(potCycle, zones, data, translator)
            .Select(p => new Row($"pot_{p.Detail}", p.Name, translator.T(".world.kind_pot"), p.Detail, p.Clock)));
        return rows;
    }

    private static bool CanJoin(CriticalEncounter encounter) =>
        encounter.State is DynamicEventState.Register or DynamicEventState.Warmup;

    private Row FateRow(Fate fate, IZone zone, GoalType? goal)
    {
        bool pot = zone.IsPotFate(fate.Id.Value);
        string state = FateStateText.For(translator, fate);
        FieldNoteTargets.TryGetDropsForFate(zone.ZoneId, fate.Id.Value, out EventDropInfo drops);
        return new Row(
            $"fate_{fate.Id.Value}",
            fate.Name,
            translator.T(pot ? ".world.kind_pot" : ".world.kind_fate"),
            pot && fate.TimeRemainingSeconds > 0
                ? $"{state} · {PotTimerUi.FormatClock(TimeSpan.FromSeconds(fate.TimeRemainingSeconds))}"
                : state,
            fate.Progress is > 0 and < 100 ? $"{fate.Progress}%" : "",
            fate.Progress / 100f,
            fate.Position,
            drops,
            goal is FateGoal(var id) && id == fate.Id);
    }

    private Row EncounterRow(CriticalEncounter encounter, IZone zone, GoalType? goal)
    {
        FieldNoteTargets.TryGetDropsForCriticalEncounter(zone.ZoneId, encounter.Id.Value, out EventDropInfo drops);
        return new Row(
            $"ce_{encounter.Id.Value}",
            encounter.Name,
            translator.T(".world.kind_critical_encounter"),
            StateText(encounter.State),
            Position: CanJoin(encounter) && !float.IsNaN(encounter.Position.X) ? encounter.Position : null,
            Drops: drops,
            Target: goal is CriticalEncounterGoal(var id) && id == encounter.Id);
    }

    private Row? TowerRow(GoalType? goal)
    {
        if (!forkedTowerConfig.ShowRegistrationCountdown
            || criticalEncounters.TryGetForkedTower() is not { State: not DynamicEventState.Battle } tower)
        {
            return null;
        }

        TimeSpan? remaining = tower.State == DynamicEventState.Register ? tower.GetTimeUntilStart() : null;
        return new Row(
            $"ce_{tower.Id.Value}",
            tower.Name,
            translator.T(".world.kind_tower"),
            remaining <= TimeSpan.Zero ? translator.T(".world.critical_encounters.registering") : StateText(tower.State),
            remaining > TimeSpan.Zero ? PotTimerUi.FormatClock(remaining.Value) : "",
            Target: goal is ForkedTowerGoal(var id) && id == tower.Id);
    }

    private string StateText(DynamicEventState state) => state switch
    {
        DynamicEventState.Inactive => translator.T(".world.critical_encounters.state_inactive"),
        DynamicEventState.Register => translator.T(".world.critical_encounters.state_register"),
        DynamicEventState.Warmup => translator.T(".world.critical_encounters.state_warmup"),
        DynamicEventState.Battle => translator.T(".world.critical_encounters.state_battle"),
        _ => state.ToString(),
    };

    private void DrawRow(Row row, float stateWidth, float kindWidth)
    {
        Vector2 pos = ImGui.GetCursorScreenPos();
        Vector2 size = new(Widgets.Available, 30f * Scale);
        Vector4 accent = Theme.Colors.Accent.Main;
        ImDrawListPtr drawList = ImGui.GetWindowDrawList();
        float pad = 8f * Scale;
        float top = pos.Y + ((size.Y - ImGui.GetTextLineHeight()) / 2f);
        drawList.AddRectFilled(pos, pos + size, ImGui.GetColorU32(row.Target ? accent with { W = 0.16f } : Theme.Colors.Panel), 2f * Scale);

        float stateRight = pos.X + size.X - pad;
        if (row.Position is { } position)
        {
            stateRight = DrawButtons(row, position, pos, size) - pad;
        }

        float kindRight = stateRight - stateWidth - (pad * 2f);
        Text(stateRight - ImGui.CalcTextSize(row.State).X, row.State, row.Target ? Theme.Colors.Text : Theme.Colors.Muted);
        Text(kindRight - ImGui.CalcTextSize(row.Kind).X, row.Kind, Theme.Colors.Muted);
        Text(pos.X + pad, row.Left, row.Target ? accent : Theme.Colors.Muted);

        Vector2 nameMin = new(pos.X + (62f * Scale), pos.Y);
        Vector2 nameMax = new(Math.Max(nameMin.X, kindRight - kindWidth - pad), pos.Y + size.Y);
        ImGui.PushClipRect(nameMin, nameMax, true);
        Text(nameMin.X, row.Name, row.Target ? accent : Theme.Colors.Text);
        float nameRight = nameMin.X + ImGui.CalcTextSize(row.Name).X;
        nameRight += pad + eventDrops.Draw(row.Drops, new Vector2(nameRight + pad, pos.Y + (6f * Scale)), 18f * Scale);
        ImGui.PopClipRect();
        if (nameRight - pad > nameMax.X && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(nameMin, nameMax))
        {
            ImGui.SetTooltip(row.Name);
        }

        if (row.Progress is > 0f and < 1f)
        {
            ImGui.SetCursorScreenPos(new Vector2(pos.X + pad, pos.Y + size.Y - (3f * Scale)));
            Widgets.Bar(row.Progress, size.X - (pad * 2f), accent);
        }

        ImGui.SetCursorScreenPos(pos);
        ImGui.Dummy(size);

        void Text(float left, string text, Vector4 color) =>
            drawList.AddText(new Vector2(left, top), ImGui.GetColorU32(color), text);
    }

    private float DrawButtons(Row row, Vector3 position, Vector2 pos, Vector2 size)
    {
        Vector2 button = new Vector2(26f, 22f) * Scale;
        float gap = 4f * Scale;
        float left = pos.X + size.X - gap - (button.X * 2f) - gap;
        float top = pos.Y + ((size.Y - button.Y) / 2f);
        if (navigation.CanPathfind)
        {
            ImGui.SetCursorScreenPos(new Vector2(left, top));
            if (IconButton(FontAwesomeIcon.Running, $"path_{row.Id}", button, "windows.main.go_to", row.Name))
            {
                navigation.PathTo(position, row.Name, row.Id);
            }
        }

        ImGui.SetCursorScreenPos(new Vector2(left + button.X + gap, top));
        if (IconButton(FontAwesomeIcon.Flag, $"flag_{row.Id}", button, ".world.flag", row.Name))
        {
            Flag(position);
        }

        return left;
    }

    private bool IconButton(FontAwesomeIcon icon, string id, Vector2 size, string tooltip, string title)
    {
        bool clicked;
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            clicked = ImGui.Button($"{icon.ToIconString()}##{id}", size);
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(translator.T(tooltip, ("title", title)));
        }

        return clicked;
    }

    private unsafe void Flag(Vector3 position)
    {
        AgentMap* map = AgentMap.Instance();
        if (map == null)
        {
            return;
        }

        map->FlagMarkerCount = 0;
        map->SetFlagMapMarker(client.TerritoryType, client.MapId, position);
    }
}
