using Newtonsoft.Json;
using BOCCHI.Common.Config.Fields;
using Ocelot.Config;
using Ocelot.Config.Fields;

namespace BOCCHI.Common.Config;

[Serializable]
[ConfigGroup("movement", GroupOrder = 10)]
public class MovementConfig : IAutoConfig
{
    [JsonIgnore]
    public int JumpWhenStuckSeconds => 3;

    [Checkbox(Order = 5, Section = "travel")]
    public bool PreferReturnOverShardWalk { get; set; } = false;

    [RebuildPathMap(Order = 6, Section = "travel")]
    public bool RebuildPathMap { get; set; }
}
