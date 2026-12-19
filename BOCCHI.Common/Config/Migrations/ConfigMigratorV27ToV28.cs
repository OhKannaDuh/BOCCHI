using Newtonsoft.Json.Linq;

namespace BOCCHI.Common.Config.Migrations;

public class ConfigMigratorV27ToV28 : IMigrator
{
    public int FromVersion => 27;

    public int ToVersion => 28;

    public JObject Migrate(JObject oldConfig)
    {
        JObject result = (JObject)oldConfig.DeepClone();
        result["Version"] = ToVersion;

        if (result["AutomatorConfig"] is JObject automator
            && automator["CombatAutorotation"] is { Type: JTokenType.Integer } combat)
        {
            automator["CombatAutorotation"] = combat.Value<int>() switch
            {
                2 => 1, // Rotation Solver Reborn to Wrath Combo
                4 => 3, // BossMod Reborn to BossMod
                int kept => kept,
            };
        }

        return result;
    }
}
