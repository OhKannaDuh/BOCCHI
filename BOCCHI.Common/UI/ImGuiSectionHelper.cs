using Dalamud.Bindings.ImGui;
using Genesis;

namespace BOCCHI.Common.UI;

public static class ImGuiSectionHelper
{
    public const float DefaultListHeight = 200f;

    public static BoundedListScope BoundedList(
        string id,
        int itemCount,
        float maxHeight = DefaultListHeight,
        float extraPerItem = 0f)
    {
        if (itemCount <= 0)
        {
            float min = ImGui.GetTextLineHeightWithSpacing() + ImGui.GetStyle().WindowPadding.Y * 2f;
            return new BoundedListScope(id, min);
        }

        float row = ImGui.GetTextLineHeightWithSpacing() + ImGui.GetFrameHeightWithSpacing() + extraPerItem;
        float padding = ImGui.GetStyle().WindowPadding.Y * 2f;
        float minHeight = row + padding;
        // Math.Clamp throws when min is above max, which happens with tall rows or a large UI scale.
        float height = Math.Clamp(itemCount * row + padding, minHeight, Math.Max(minHeight, maxHeight));
        return new BoundedListScope(id, height);
    }

    public readonly struct BoundedListScope : IDisposable
    {
        public bool IsOpen { get; }

        public BoundedListScope(string id, float maxHeight)
        {
            IsOpen = ImGui.BeginChild(id, new(Widgets.Available, maxHeight), true);
        }

        public void Dispose()
        {
            ImGui.EndChild();
        }
    }
}
