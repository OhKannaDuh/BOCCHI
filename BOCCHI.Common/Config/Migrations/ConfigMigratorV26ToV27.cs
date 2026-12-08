using Newtonsoft.Json.Linq;

namespace BOCCHI.Common.Config.Migrations;

public class ConfigMigratorV26ToV27 : IMigrator
{
    public int FromVersion => 26;

    public int ToVersion => 27;

    public JObject Migrate(JObject oldConfig)
    {
        JObject result = (JObject)oldConfig.DeepClone();
        result["Version"] = ToVersion;

        if (result["UIConfig"] is JObject ui && ui["Language"] is { Type: JTokenType.Integer } language)
        {
            int old = language.Value<int>();
            ui["Language"] = old is >= 1 and <= 3 ? old + 1 : 0;
        }

        return result;
    }
}
