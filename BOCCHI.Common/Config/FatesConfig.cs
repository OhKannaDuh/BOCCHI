using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Config.Fields;
using Dalamud.Interface;
using Newtonsoft.Json;
using Ocelot.Config;
using Ocelot.Config.Fields;

namespace BOCCHI.Common.Config;

[Serializable]
[ConfigGroup("automation", GroupOrder = 0, Order = 2, Icon = FontAwesomeIcon.Dragon)]
public class FatesConfig : IAutoConfig
{
    [IntRange(0, 100, Order = 0, Section = "skip")]
    public int MaxFateProgressPercent { get; set; } = 50;

    [DisabledFateIds(Order = 1, Section = "allowlist")]
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public HashSet<uint> DisabledFateIds { get; set; } = [];

    public bool IsFateEnabled(uint fateId) => !DisabledFateIds.Contains(fateId);

    public bool ShouldSkipByProgress(byte progress) =>
        MaxFateProgressPercent > 0 && progress >= MaxFateProgressPercent;

    public bool IsFateEnabledForIllegalMode(uint fateId, bool isPotFate, bool preferPotFates)
    {
        if (IsFateEnabled(fateId))
        {
            return true;
        }

        return isPotFate && preferPotFates;
    }

    public bool IsPotFallbackGatingEnabled(PotCycleSnapshot cycle, AutomatorConfig automator) =>
        IsPotFallbackGatingEnabled(
            (uint)cycle.PredictedNextPotFateId,
            automator.PreferPotFates,
            automator.ShouldFarmPotChests,
            automator.ShouldPrepositionToPots);

    public bool IsPotFallbackGatingEnabled(
        uint predictedNextPotFateId,
        bool preferPotFates,
        bool shouldFarmPotChests,
        bool shouldPrepositionToPots)
    {
        if (!shouldFarmPotChests && !shouldPrepositionToPots)
        {
            return false;
        }

        if (predictedNextPotFateId == 0)
        {
            return false;
        }

        return IsFateEnabledForIllegalMode(
            predictedNextPotFateId,
            isPotFate: true,
            preferPotFates);
    }
}
