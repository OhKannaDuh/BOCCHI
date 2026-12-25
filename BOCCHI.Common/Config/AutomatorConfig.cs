using BOCCHI.Common.Config.Fields;
using Dalamud.Interface;
using Newtonsoft.Json;
using Ocelot.Config;
using Ocelot.Config.Fields;

namespace BOCCHI.Common.Config;

[Serializable]
[ConfigGroup("automation", GroupOrder = 0, Order = 0, Icon = FontAwesomeIcon.SlidersH)]
public class AutomatorConfig : IAutoConfig
{
    [Checkbox(Switch = true, Order = 0, Section = "activities")]
    public bool ShouldDoFates { get; set; } = true;

    [Checkbox(Order = 1, Section = "activities")]
    public bool PreferPotFates { get; set; } = false;

    [Checkbox(Switch = true, Order = 2, Section = "activities")]
    public bool ShouldFarmPotChests { get; set; } = false;

    [Checkbox(Switch = true, Order = 2, Section = "activities")]
    public bool ShouldFarmRerollPotChests { get; set; } = true;

    [Checkbox(Switch = true, Order = 3, Section = "activities")]
    public bool ShouldPrepositionToPots { get; set; } = true;

    [Checkbox(Switch = true, Order = 4, Section = "activities")]
    public bool ShouldDoCriticalEncounters { get; set; } = true;

    [JsonIgnore]
    public int LeaveFateTravelForCeSeconds => 90;

    [Checkbox(Order = 6, Indent = 1, Section = "activities")]
    public bool LeaveEngagedFateForCriticalEncounter { get; set; } = false;

    [EnumSelectDisplay<CombatAutorotation, CombatAutorotationDisplay>(Order = 7, Section = "combat")]
    public CombatAutorotation CombatAutorotation { get; set; } = CombatAutorotation.WrathCombo;

    [WrathOccultOptionBlacklist(Order = 7, Indent = 1, Requires = nameof(UsesWrathCombo), Section = "combat")]
    [JsonProperty(ObjectCreationHandling = ObjectCreationHandling.Replace)]
    public HashSet<string> DisabledWrathOccultOptions { get; set; } = [];

    public bool UsesWrathCombo => CombatAutorotation == CombatAutorotation.WrathCombo;

    [BossModPresetOptions(Order = 7, Section = "combat")]
    public bool UpdateBossModPresetsAutomatically { get; set; } = false;

    public bool BossModMaxDistanceByRole { get; set; } = true;

    public bool BossModMeleeOnHitbox { get; set; } = true;

    public float BossModMaxDistance { get; set; } = 15f;

    public float BossModMaxDistanceMelee { get; set; } = 2.6f;

    public float BossModMaxDistanceRanged { get; set; } = 15f;

    public BossModOverdodge BossModOverdodge { get; set; } = BossModOverdodge.None;

    public BossModMovementDelay BossModMovementDelay { get; set; } = BossModMovementDelay.None;

    public bool BossModSeparateDodgeDelay { get; set; } = false;

    public BossModMovementDelay BossModDodgeMovementDelay { get; set; } = BossModMovementDelay.None;

    [Checkbox(Order = 8, Section = "travel")]
    public bool StayMountedWhileWaitingForCe { get; set; } = false;

    [Checkbox(Order = 9, Section = "travel")]
    public bool StopAfterReturn { get; set; } = false;

    [Checkbox(Switch = true, Order = 6, Section = "activities")]
    public bool PhantomJobsLevelingMode { get; set; } = false;

    [Checkbox(Switch = true, Order = 11, Section = "triage")]
    public bool EnableTriageMode { get; set; } = false;

    [TriageRaiseJob(Order = 12, Indent = 1, Requires = nameof(EnableTriageMode), Section = "triage")]
    public TriageRaiseJobPreference PreferredTriageRaiseJob { get; set; } = TriageRaiseJobPreference.PhantomChemist;

    [IntRange(0, 30, Order = 12, Indent = 1, Requires = nameof(EnableTriageMode), Section = "triage")]
    public int TriageDelaySeconds { get; set; } = 0;

    [Checkbox(Switch = true, Order = 13, Section = "treasure")]
    public bool EnableAutomaticTreasureHuntDuringIllegalMode { get; set; } = false;

    [Checkbox(
        Order = 14,
        Indent = 1,
        Requires = nameof(EnableAutomaticTreasureHuntDuringIllegalMode),
        Section = "treasure")]
    public bool PauseAutoTreasureHuntForFate { get; set; } = false;

    [Checkbox(
        Order = 15,
        Indent = 1,
        Requires = nameof(EnableAutomaticTreasureHuntDuringIllegalMode),
        Section = "treasure")]
    public bool PauseAutoTreasureHuntForPots { get; set; } = true;

    [Checkbox(
        Order = 16,
        Indent = 1,
        Requires = nameof(EnableAutomaticTreasureHuntDuringIllegalMode),
        Section = "treasure")]
    public bool PauseAutoTreasureHuntForCriticalEncounter { get; set; } = false;

    [Checkbox(
        Switch = true,
        Order = 17,
        Indent = 1,
        DisabledWhen = nameof(EnableAutomaticTreasureHuntDuringIllegalMode),
        Section = "treasure")]
    public bool ShouldCastTreasureSight { get; set; } = false;

    [IntRange(
        60,
        600,
        Order = 18,
        Indent = 2,
        Requires = nameof(UsesTreasureSightInterval),
        Section = "treasure")]
    public int TreasureSightRecastIntervalSeconds { get; set; } = 120;

    public bool UsesTreasureSightInterval =>
        EnableAutomaticTreasureHuntDuringIllegalMode || ShouldCastTreasureSight;

    [JsonIgnore]
    public int MaxRemoteIdleTimeSeconds => 10;

    [IntRange(1, 99, Order = 21, Section = "repair")]
    public int AutoRepairThreshold { get; set; } = 30;

    [EnumSelectDisplay<AutoRepairMethod, AutoRepairMethodDisplay>(Order = 22, Section = "repair")]
    public AutoRepairMethod AutoRepairMethod { get; set; } = AutoRepairMethod.SelfRepair;

    [Checkbox(Switch = true, Order = 23, Section = "death")]
    public bool AutoAcceptRaise { get; set; } = false;

    [Checkbox(Switch = true, Order = 24, Section = "death")]
    public bool ReturnToBaseCampAfterDeath { get; set; } = false;

    [IntRange(10, 300, Order = 25, Indent = 1, Requires = nameof(ReturnToBaseCampAfterDeath), Section = "death")]
    public int ReturnAfterDeathDelaySeconds { get; set; } = 60;
}
