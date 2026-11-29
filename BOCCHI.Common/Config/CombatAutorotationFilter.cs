using Ocelot.Config.Renderers.Enum;
using Ocelot.Services.PluginStatus;

namespace BOCCHI.Common.Config;

public class CombatAutorotationFilter(IPluginStatus plugins, AutomatorConfig config)
    : IEnumFilter<CombatAutorotation>
{
    private const string BossModReborn = "BossModReborn";

    public bool Filter(CombatAutorotation value)
    {
        // Never hide the saved choice, or the list shows a backend the user did not pick.
        if (value == CombatAutorotation.None || value == config.CombatAutorotation)
        {
            return true;
        }

        return value switch
        {
            CombatAutorotation.WrathCombo => true,
            CombatAutorotation.BossMod => true,
            CombatAutorotation.RotationSolverReborn =>
                plugins.IsLoaded(CombatPluginPresence.RotationSolver),
            CombatAutorotation.BossModReborn => plugins.IsLoaded(BossModReborn),
            _ => false,
        };
    }
}
