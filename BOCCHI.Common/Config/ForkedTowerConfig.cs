using Dalamud.Interface;
using Newtonsoft.Json;
using Ocelot.Config;
using Ocelot.Config.Fields;

namespace BOCCHI.Common.Config;

[Serializable]
[ConfigGroup("forked_tower", GroupOrder = 22, Heading = "activities", Icon = FontAwesomeIcon.ChessRook)]
public class ForkedTowerConfig : IAutoConfig
{
    [Checkbox(Order = 0)]
    public bool DrawPotentialTrapPositions { get; set; } = true;

    [Checkbox(Order = 1)]
    public bool ShowRegistrationCountdown { get; set; } = true;

    [JsonIgnore]
    public float TrapDrawRange => 150f;

    [Checkbox(Switch = true, Order = 3)]
    public bool AutoRegisterInIllegalMode { get; set; } = false;
}
