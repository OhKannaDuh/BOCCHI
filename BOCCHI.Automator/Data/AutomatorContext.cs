using BOCCHI.Common.Services;

namespace BOCCHI.Automator.Data;

public interface IAutomatorContext
{
    AutomatorRunMode RunMode { get; }

    bool Enabled { get; }

    bool IsIllegalMode { get; }

    bool IsPotsAndTreasure { get; }

    bool IsCompletionist { get; }

    void Toggle();

    void TogglePotsAndTreasure();

    void ToggleCompletionist();

    void SetRunMode(AutomatorRunMode mode);

    bool HasRelicTargets { get; }

    bool OnlyPursuesTargets { get; }

    string? StartedBy { get; }

    void SetRelicTargets(IEnumerable<uint> fateIds, IEnumerable<uint> criticalEncounterIds, string? startedBy = null);

    bool PursuesFate(uint fateId, IFieldNoteTracker fieldNotes);

    bool PursuesCriticalEncounter(uint encounterId, IFieldNoteTracker fieldNotes);

    event Action<bool>? OnToggle;
}

public class AutomatorContext : IAutomatorContext
{
    public AutomatorRunMode RunMode { get; private set; }

    public bool Enabled => RunMode != AutomatorRunMode.Off;

    public bool IsIllegalMode => RunMode == AutomatorRunMode.IllegalMode;

    public bool IsPotsAndTreasure => RunMode == AutomatorRunMode.PotsAndTreasure;

    public bool IsCompletionist => RunMode == AutomatorRunMode.Completionist;

    private HashSet<uint>? relicFates;

    private HashSet<uint>? relicCriticalEncounters;

    public bool HasRelicTargets => relicFates != null;

    public bool OnlyPursuesTargets => IsCompletionist || HasRelicTargets;

    public string? StartedBy { get; private set; }

    public void SetRelicTargets(IEnumerable<uint> fateIds, IEnumerable<uint> criticalEncounterIds, string? startedBy = null)
    {
        StartedBy = startedBy;
        relicFates = [.. fateIds];
        relicCriticalEncounters = [.. criticalEncounterIds];
    }

    public bool PursuesFate(uint fateId, IFieldNoteTracker fieldNotes) =>
        relicFates?.Contains(fateId) ?? fieldNotes.ShouldPursueFate(fateId);

    public bool PursuesCriticalEncounter(uint encounterId, IFieldNoteTracker fieldNotes) =>
        relicCriticalEncounters?.Contains(encounterId) ?? fieldNotes.ShouldPursueCriticalEncounter(encounterId);

    public void Toggle()
    {
        SetRunMode(IsIllegalMode ? AutomatorRunMode.Off : AutomatorRunMode.IllegalMode);
    }

    public void TogglePotsAndTreasure()
    {
        SetRunMode(IsPotsAndTreasure ? AutomatorRunMode.Off : AutomatorRunMode.PotsAndTreasure);
    }

    public void ToggleCompletionist()
    {
        SetRunMode(IsCompletionist ? AutomatorRunMode.Off : AutomatorRunMode.Completionist);
    }

    public void SetRunMode(AutomatorRunMode mode)
    {
        if (mode != AutomatorRunMode.IllegalMode)
        {
            relicFates = null;
            relicCriticalEncounters = null;
            StartedBy = null;
        }

        if (RunMode == mode)
        {
            return;
        }

        bool wasEnabled = Enabled;
        RunMode = mode;
        bool nowEnabled = Enabled;
        if (wasEnabled != nowEnabled)
        {
            OnToggle?.Invoke(nowEnabled);
        }
    }

    public event Action<bool>? OnToggle;
}
