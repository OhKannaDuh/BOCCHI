using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using Ocelot.Services.Translation;
using Ocelot.Services.WindowManager;
using Ocelot.Windows;

namespace BOCCHI.UI;

public class MinimizeTitleBarContributor(IMainRenderer renderer, ITranslator<MainWindow> translator) : IMainWindowTitleBarContributor
{
    public void Contribute(ICollection<TitleBarButton> buttons)
    {
        TitleBarButton button = new()
        {
            Icon = FontAwesomeIcon.CompressAlt,
            IconOffset = new Vector2(2, 2),
            ShowTooltip = () => ImGui.SetTooltip(translator.T(renderer.Minimized ? ".restore_tooltip" : ".minimize_tooltip")),
        };
        button.Click = m =>
        {
            if (m != ImGuiMouseButton.Left)
            {
                return;
            }

            renderer.Minimized = !renderer.Minimized;
            button.Icon = renderer.Minimized ? FontAwesomeIcon.ExpandAlt : FontAwesomeIcon.CompressAlt;
        };
        buttons.Add(button);
    }
}
