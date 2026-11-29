using Newtonsoft.Json.Linq;

namespace BOCCHI.Common.Config.Migrations;

public class ConfigMigratorV25ToV26 : IMigrator
{
    public int FromVersion => 25;

    public int ToVersion => 26;

    public JObject Migrate(JObject oldConfig)
    {
        JObject result = (JObject)oldConfig.DeepClone();
        result["Version"] = ToVersion;

        if (result["AutomatorConfig"] is not JObject automator)
        {
            automator = new JObject();
            result["AutomatorConfig"] = automator;
        }

        if (result["MovementConfig"]?["PreferReturnOverShardWalk"] is { Type: JTokenType.Boolean } preferReturn)
        {
            automator["PreferReturnOverShardWalk"] = preferReturn.Value<bool>();
        }

        if (result["PotsConfig"] is JObject pots && pots["ShouldFarmRerollPotChests"] is { Type: JTokenType.Boolean } reroll)
        {
            automator["ShouldFarmRerollPotChests"] = reroll.Value<bool>();
            pots.Remove("ShouldFarmRerollPotChests");
        }

        result.Remove("MovementConfig");
        result.Remove("CombatMovementConfig");
        return result;
    }
}
