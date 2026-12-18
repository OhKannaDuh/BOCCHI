using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.UI;
using BOCCHI.MobFarmer.Services;
using Ocelot.Services.Translation;
using Ocelot.Windows;

namespace BOCCHI.MobFarmer;

public class MobFarmerRenderer
(
    IMobScanner scanner,
    MobFarmerPanelState panelState,
    MobFarmerConfig config,
    ITranslator<MainWindow> translator
) : IDynamicRenderer
{
    public MainWindowSection Section => MainWindowSection.MobFarmer;

    public void Render()
    {
        panelState.MarkRendered();

        BocchiUi.DrawIntro(translator.T(".automation.mob_farmer.description"));

        BocchiUi.LabelledValue(translator.T(".automation.mob_farmer.not_engaged"), scanner.NotInCombat.Count.ToString());
        BocchiUi.LabelledValue(translator.T(".automation.mob_farmer.engaged"), scanner.InCombat.Count.ToString());
        BocchiUi.LabelledValue(translator.T(".automation.mob_farmer.selected_mobs"), config.Mobs.Count.ToString());
        BocchiUi.MutedWrapped(translator.T(".automation.mob_farmer.configure_mobs"));
    }

    public bool ShouldRender() => true;
}
