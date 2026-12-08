using Ocelot.Config.Renderers.Enum;
using Ocelot.Extensions;
using Ocelot.Services.Translation;

namespace BOCCHI.Common.Config;

public enum AutoRepairMethod
{
    SelfRepair = 0,

    MenderNpc = 1,

    PreferMender = 2,
}

public sealed class AutoRepairMethodDisplay(ITranslator<AutoRepairMethodDisplay> translator) : IEnumDisplay<AutoRepairMethod>
{
    public string Display(AutoRepairMethod value) =>
        translator.T($"config.automator.fields.auto_repair_method.options.{value.ToString().ToSnakeCase()}");
}
