using Ocelot.Config.Renderers.Enum;
using Ocelot.Extensions;
using Ocelot.Services.Translation;

namespace BOCCHI.Common.Config;

public enum CombatAutorotation
{
    None = 0,
    WrathCombo = 1,
    BossMod = 3,
}

public class CombatAutorotationDisplay(ITranslator<CombatAutorotationDisplay> translator) : IEnumDisplay<CombatAutorotation>
{
    public string Display(CombatAutorotation value) => Label(translator, value);

    public static string Label(ITranslator translator, CombatAutorotation value) =>
        translator.T($"config.automator.fields.combat_autorotation.options.{value.ToString().ToSnakeCase()}");
}

public static class CombatAutorotationExtensions
{
    public static bool UsesCombatAutomation(this CombatAutorotation value) =>
        value != CombatAutorotation.None;

    public static string? RequiredPlugin(this CombatAutorotation value) => value switch
    {
        CombatAutorotation.WrathCombo => "WrathCombo",
        CombatAutorotation.BossMod => "BossMod",
        _ => null,
    };
}
