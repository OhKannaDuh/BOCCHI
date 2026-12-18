using Dalamud.Bindings.ImGui;
using Genesis;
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

    public static Vector4 Header => Theme.Colors.Accent.Heading;

    public static Vector4 Muted => Theme.Colors.Muted;

    public static readonly Vector4 Good = new(0.55f, 0.92f, 0.62f, 1f);
    public static readonly Vector4 Warn = new(0.96f, 0.77f, 0.26f, 1f);
    public static readonly Vector4 Bad = new(1.00f, 0.45f, 0.25f, 1f);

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

    public static void WarnWrapped(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, Warn);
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

    public static bool ComboRow(string label, ref int index, string[] options, string? help = null, string? disabledHelp = null)
    {
        int current = index;
        int picked = index;
        Widgets.ComboRow(
            label,
            options[index],
            () =>
            {
                for (int i = 0; i < options.Length; i++)
                {
                    if (ImGui.Selectable(options[i], i == current))
                    {
                        picked = i;
                    }
                }
            },
            help,
            disabledHelp);
        index = picked;
        return picked != current;
    }

    public static void DrawStatusChip(string label, StatusChipKind kind) =>
        Widgets.Chip(label, kind switch
        {
            StatusChipKind.Ok => Good,
            StatusChipKind.Warn => Warn,
            _ => Muted,
        });

    public static void DrawPercentBar(float fraction, float width, string overlay)
    {
        float gap = 8f;
        float labelW = string.IsNullOrEmpty(overlay) ? 0f : ImGui.CalcTextSize(overlay).X + gap;
        float y = ImGui.GetCursorPosY();
        ImGui.SetCursorPosY(y + (ImGui.GetTextLineHeight() * 0.4f));
        Widgets.Bar(fraction, Math.Max(48f, width - labelW), fraction >= 1f ? Good : Theme.Colors.Accent.Main);
        if (!string.IsNullOrEmpty(overlay))
        {
            ImGui.SameLine(0f, gap);
            ImGui.SetCursorPosY(y);
            MutedText(overlay);
        }
    }
}
