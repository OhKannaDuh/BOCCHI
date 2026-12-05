using BOCCHI.Common.Config.Fields;
using Dalamud.Interface;
using Newtonsoft.Json;
using Ocelot.Config;
using Ocelot.Config.Fields;

namespace BOCCHI.Common.Config;

[Serializable]
[ConfigGroup("automation", GroupOrder = 0, Order = 3, Icon = FontAwesomeIcon.ShieldAlt)]
public class CriticalEncountersConfig : IAutoConfig
{
    [DisabledCriticalEncounterIds(Order = 0, Section = "allowlist")]
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public HashSet<uint> DisabledCriticalEncounterIds { get; set; } = [];

    public bool IsCriticalEncounterEnabled(uint criticalEncounterId) =>
        !DisabledCriticalEncounterIds.Contains(criticalEncounterId);
}
