using BOCCHI.Automator.Services;
using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.Services;
using BOCCHI.Common.UI;
using BOCCHI.Treasure;
using BOCCHI.Treasure.Services;
using Dalamud.Bindings.ImGui;
using Ocelot.Services.Translation;
using Ocelot.Windows;

namespace BOCCHI.Automator;

public class PotsTreasureRenderer
(
    Func<IPotsTreasureMode> potsTreasureFactory,
    ITreasureHunter hunter,
    ICarrotHunter carrotHunter,
    TreasureConfig treasureConfig,
    ITranslator<MainWindow> translator
) : IDynamicRenderer
{
    private IPotsTreasureMode? potsTreasure;

    private IPotsTreasureMode PotsTreasure => potsTreasure ??= potsTreasureFactory();

    public MainWindowSection Section => MainWindowSection.PotsTreasure;

    public void Render()
    {
        if (!PotsTreasure.Running)
        {
            BocchiUi.DrawIntro(translator.T(".automation.pots_treasure.description"));
        }
        else if (PotsTreasure.Paused)
        {
            if (ImGui.Button(translator.T(".automation.pots_treasure.resume")))
            {
                PotsTreasure.Resume();
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(translator.T(".automation.pots_treasure.resume_tooltip"));
            }
        }
        else
        {
            if (ImGui.Button(translator.T(".automation.pots_treasure.pause")))
            {
                PotsTreasure.Pause();
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(translator.T(".automation.pots_treasure.pause_tooltip"));
            }
        }

        if (!PotsTreasure.Running)
        {
            return;
        }

        ImGui.Spacing();
        if (PotsTreasure.Phase == PotsTreasurePhase.HuntingCarrots)
        {
            BocchiUi.LabelledValue(translator.T(".treasure.fortune_carrots"), carrotHunter.FortuneCarrotsRemaining.ToString());
        }

        if (PotsTreasure.Phase == PotsTreasurePhase.Hunting && !hunter.Running && !PotsTreasure.Paused)
        {
            if (ImGui.Button(translator.T(".automation.pots_treasure.resume_treasure_hunt")))
            {
                PotsTreasure.ResumeTreasureHunt();
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(translator.T(".automation.pots_treasure.resume_treasure_hunt_tooltip"));
            }
        }

        if (hunter.ManagedByPotsTreasure && (hunter.Running || hunter.Elapsed > TimeSpan.Zero))
        {
            ImGui.Spacing();
            if (hunter.Elapsed > TimeSpan.Zero)
            {
                BocchiUi.LabelledValue(translator.T(".treasure.elapsed"), $"{hunter.Elapsed:mm\\:ss}");
            }

            TreasureHuntStatusUi.DrawProgress(hunter, translator, treasureConfig);
        }
    }

    public bool ShouldRender() => true;
}
