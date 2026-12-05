using Dalamud.Interface;
using Ocelot.Config;
using Ocelot.Config.Fields;

namespace BOCCHI.Common.Config;

[Serializable]
[ConfigGroup("automation", GroupOrder = 0, Order = 1, Icon = FontAwesomeIcon.Clock)]
public class PotsConfig : IAutoConfig
{
    [IntRange(0, 15, Order = 0)]
    public int MinPotFateMinutesRemaining { get; set; }

    [IntRange(0, 15, Order = 1)]
    public int PotSpawnLeadMinutes { get; set; } = 3;

    [IntRange(0, 30, Order = 2)]
    public int FateFallbackCutoffMinutes { get; set; } = 5;

    [IntRange(0, 30, Order = 3)]
    public int CeFallbackCutoffMinutes { get; set; } = 10;

    public bool ShouldSkipLivePot(long timeRemainingSeconds) =>
        MinPotFateMinutesRemaining > 0
        && timeRemainingSeconds > 0
        && timeRemainingSeconds < MinPotFateMinutesRemaining * 60L;
}
