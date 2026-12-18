using BOCCHI.Common.Config.Fields;
using BOCCHI.Common.Services;
using BOCCHI.Common.UI;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;
using Ocelot.Config.Renderers;
using Ocelot.Extensions;
using Ocelot.Services.Translation;
using Ocelot.UI;
using System.Numerics;
using System.Reflection;

namespace BOCCHI.Common.Config.Renderers;

public sealed class Mp3SoundSelectRenderer(IMp3SoundPlayer sounds) : IFieldRenderer<Mp3SoundSelectAttribute>
{
    public bool Render(object target, PropertyInfo prop, Mp3SoundSelectAttribute attr, Type owner, ITranslator translator)
    {
        if (prop.PropertyType != typeof(string))
        {
            throw new InvalidOperationException(
                $"[Mp3SoundSelectRenderer] must be used on string properties. " +
                $"{prop.DeclaringType?.Name}.{prop.Name} is {prop.PropertyType.Name}.");
        }

        string current = (string?)prop.GetValue(target) ?? "Moogle";
        IReadOnlyList<string> options = sounds.ListSounds();
        if (options.Count == 0)
        {
            options = ["Moogle"];
        }

        bool changed = false;

        BocchiUi.PushFieldStyle();
        try
        {
            float comboWidth = ImGui.CalcTextSize("Game OverXXXX").X + ImGui.GetStyle().FramePadding.X * 4f;
            float folderWidth = ImGui.GetFrameHeight() * 1.5f;
            changed = OcelotWidgets.SettingRow(
                prop.Label(owner, translator),
                new Vector2(comboWidth + ImGui.GetStyle().ItemSpacing.X + folderWidth, ImGui.GetFrameHeight()),
                () =>
                {
                    bool picked = SoundCombo(options, comboWidth, ref current);
                    ImGui.SameLine();
                    if (FolderButton(translator, prop, owner, folderWidth))
                    {
                        sounds.OpenSoundsFolder();
                    }

                    return picked;
                },
                () => prop.Tooltip(owner, translator));
        }
        finally
        {
            BocchiUi.PopFieldStyle();
        }

        if (changed)
        {
            prop.SetValue(target, current);
        }

        return changed;
    }

    private bool SoundCombo(IReadOnlyList<string> options, float width, ref string current)
    {
        bool changed = false;
        ImGui.SetNextItemWidth(width);
        if (!ImGui.BeginCombo("##sound", current))
        {
            return false;
        }

        foreach (string name in options)
        {
            bool selected = string.Equals(name, current, StringComparison.OrdinalIgnoreCase);
            if (ImGui.Selectable(name, selected))
            {
                current = name;
                changed = true;
                sounds.Play(name);
            }

            if (selected)
            {
                ImGui.SetItemDefaultFocus();
            }
        }

        ImGui.EndCombo();
        return changed;
    }

    private static bool FolderButton(ITranslator translator, PropertyInfo prop, Type owner, float width)
    {
        string tipKey = prop.GetFieldLabelKey(owner).Replace(".label", ".open_folder", StringComparison.Ordinal);
        string tip = translator.Has(tipKey)
            ? translator.T(tipKey)
            : "Open sound folder — drop MP3s here to add your own.";

        bool clicked;
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            clicked = ImGui.Button($"{FontAwesomeIcon.FolderOpen.ToIconString()}##hunt_sound_folder", new Vector2(width, 0f));
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip(tip);
        }

        return clicked;
    }
}
