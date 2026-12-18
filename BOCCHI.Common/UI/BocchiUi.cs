using Dalamud.Bindings.ImGui;
using Ocelot.UI;
using System.Numerics;

namespace BOCCHI.Common.UI;

public static class BocchiUi
{
    public enum StatusChipKind
    {
        Ok,
        Warn,
        Muted,
    }

    public static readonly Vector4 Header = OcelotUi.Header;
    public static readonly Vector4 Muted = OcelotTheme.Slate;
    public static readonly Vector4 Good = new(0.55f, 0.92f, 0.62f, 1f);
    public static readonly Vector4 Warn = new(0.96f, 0.77f, 0.26f, 1f);
    public static readonly Vector4 Bad = new(0.98f, 0.52f, 0.52f, 1f);

    private static readonly Vector4 ChipOkBg = new(0.14f, 0.32f, 0.20f, 0.95f);
    private static readonly Vector4 ChipWarnBg = new(0.38f, 0.28f, 0.08f, 0.95f);
    private static readonly Vector4 ChipMutedBg = OcelotTheme.Control;
    private static readonly Vector4 ChipOkFg = new(0.78f, 0.96f, 0.82f, 1f);
    private static readonly Vector4 ChipWarnFg = new(1.00f, 0.92f, 0.68f, 1f);
    private static readonly Vector4 ChipMutedFg = OcelotTheme.Ivory;

    private static readonly Vector4 BarGood = new(0.22f, 0.58f, 0.34f, 1f);
    private static readonly Vector4 BarWarn = new(0.58f, 0.44f, 0.14f, 1f);
    private static readonly Vector4 BarEmpty = OcelotTheme.Control;

    public const float PanelPadX = 12f;
    public const float PanelPadY = 10f;
    public const float FieldFrameRounding = 6f;

    public const float PanelGap = 8f;

    private static readonly Stack<(float Width, float MinHeight, bool Highlighted)> PanelStack = new();

    private static readonly Dictionary<uint, float> RowHeights = [];

    public static void SectionTitle(string text)
    {
        ImGui.TextColored(Header, text);
    }

    public static void MutedText(string text)
    {
        ImGui.TextColored(Muted, text);
    }

    public static void MutedWrapped(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, Muted);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    public static void LabelledValue(string label, string value)
    {
        ImGui.TextColored(Header, label);
        ImGui.SameLine(0f, 8f);
        MutedText(value);
    }

    public static void LabelledValue(string label, object value) =>
        LabelledValue(label, value.ToString() ?? string.Empty);

    public static void DrawIntro(string blurb)
    {
        MutedWrapped(blurb);
        ImGui.Dummy(new Vector2(0, 4));
    }

    public static void PanelRow(string id, params (float Width, bool Highlighted, Action Draw)[] panels)
    {
        uint key = ImGui.GetID(id);
        float minHeight = RowHeights.GetValueOrDefault(key);
        Vector2 start = ImGui.GetCursorPos();
        float x = start.X;
        float bottom = start.Y;
        float tallest = 0f;

        for (int i = 0; i < panels.Length; i++)
        {
            (float width, bool highlighted, Action draw) = panels[i];
            ImGui.SetCursorPos(new Vector2(x, start.Y));
            BeginPanel($"{id}{i}", width, minHeight, highlighted);
            ImGui.PushTextWrapPos(x + width - PanelPadX);
            draw();
            ImGui.PopTextWrapPos();
            tallest = Math.Max(tallest, EndPanel());
            bottom = Math.Max(bottom, ImGui.GetCursorPosY());
            x += width + PanelGap;
        }

        RowHeights[key] = tallest;
        ImGui.SetCursorPos(new Vector2(start.X, bottom - ImGui.GetStyle().ItemSpacing.Y));
        ImGui.Dummy(Vector2.Zero);
    }

    public static bool BeginPanel(string id) => BeginPanel(id, ImGui.GetContentRegionAvail().X, 0f, false);

    private static bool BeginPanel(string id, float width, float minHeight, bool highlighted)
    {
        ImGui.PushID(id);
        PanelStack.Push((width, minHeight, highlighted));

        ImDrawListPtr drawList = ImGui.GetWindowDrawList();
        drawList.ChannelsSplit(2);
        drawList.ChannelsSetCurrent(1);

        ImGui.BeginGroup();
        ImGui.Dummy(new Vector2(width, PanelPadY));
        ImGui.Indent(PanelPadX);
        return true;
    }

    public static float EndPanel()
    {
        if (PanelStack.Count == 0)
        {
            return 0f;
        }

        (float width, float minHeight, bool highlighted) = PanelStack.Pop();

        ImGui.Unindent(PanelPadX);
        ImGui.Dummy(new Vector2(width, PanelPadY));
        ImGui.EndGroup();

        Vector2 min = ImGui.GetItemRectMin();
        Vector2 max = ImGui.GetItemRectMax();
        max.X = min.X + width;
        float height = max.Y - min.Y;
        float extra = Math.Max(0f, minHeight - height);
        max.Y += extra;

        ImDrawListPtr drawList = ImGui.GetWindowDrawList();
        drawList.ChannelsSetCurrent(0);
        OcelotWidgets.DrawCard(min, max, highlighted ? OcelotTheme.GoldBright : OcelotTheme.PanelBorder);
        drawList.ChannelsMerge();

        ImGui.PopID();
        ImGui.Dummy(new Vector2(0, 8 + extra));
        return height;
    }

    public static bool DrawStatusChip(string label, StatusChipKind kind)
    {
        Vector4 bg = kind switch
        {
            StatusChipKind.Ok => ChipOkBg,
            StatusChipKind.Warn => ChipWarnBg,
            _ => ChipMutedBg,
        };
        Vector4 fg = kind switch
        {
            StatusChipKind.Ok => ChipOkFg,
            StatusChipKind.Warn => ChipWarnFg,
            _ => ChipMutedFg,
        };

        ImGui.PushStyleColor(ImGuiCol.Button, bg);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, bg);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, bg);
        ImGui.PushStyleColor(ImGuiCol.Text, fg);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 11f);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(10f, 3f));
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 0f);
        bool clicked = ImGui.SmallButton(label);
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor(4);
        return clicked;
    }

    public static void DrawPercentBar(float fraction, float width, string overlay)
    {
        float clamped = Math.Clamp(fraction, 0f, 1f);
        Vector4 fill = clamped >= 1f ? BarGood : clamped > 0f ? BarWarn : BarEmpty;

        float gap = 8f;
        float labelW = string.IsNullOrEmpty(overlay) ? 0f : ImGui.CalcTextSize(overlay).X + gap;
        float barW = Math.Max(48f, width - labelW);

        ImGui.PushStyleColor(ImGuiCol.PlotHistogram, fill);
        ImGui.ProgressBar(clamped, new Vector2(barW, ImGui.GetFrameHeight()), string.Empty);
        ImGui.PopStyleColor();

        if (!string.IsNullOrEmpty(overlay))
        {
            ImGui.SameLine(0f, gap);
            ImGui.AlignTextToFramePadding();
            MutedText(overlay);
        }
    }

    public static void PushFieldStyle()
    {
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, FieldFrameRounding);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(8f, 4f));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 6f));
    }

    public static void PopFieldStyle() => ImGui.PopStyleVar(3);
}
