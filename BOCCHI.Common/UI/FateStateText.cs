using BOCCHI.Common.Data.Fates;
using Ocelot.Services.Translation;

namespace BOCCHI.Common.UI;

public static class FateStateText
{
    public static string For(ITranslator translator, Fate fate) => fate.State.ToString() switch
    {
        "Preparing" => translator.T("windows.main.world.fates.state_preparation"),
        "Running" => translator.T("windows.main.world.fates.state_running"),
        "Ending" => translator.T("windows.main.world.fates.state_ending"),
        _ => fate.State.ToString(),
    };
}
