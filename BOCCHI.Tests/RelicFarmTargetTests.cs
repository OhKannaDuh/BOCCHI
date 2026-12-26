using BOCCHI.Automator.Data;
using BOCCHI.Common.Data.EventDrops;
using BOCCHI.Common.Services;
using Xunit;

namespace BOCCHI.Tests;

public class RelicFarmTargetTests
{
    private sealed class NotesWantEverything : IFieldNoteTracker
    {
        public bool HasNote(MonsterNote note) => false;

        public bool HasEntry(FieldNoteTargets.Entry entry) => false;

        public bool ShouldPursueFate(uint fateId) => true;

        public bool ShouldPursueCriticalEncounter(uint encounterId) => true;
    }

    [Fact]
    public void RelicTargetsReplaceTheMissingNoteTargets()
    {
        var context = new AutomatorContext();
        var notes = new NotesWantEverything();
        context.SetRelicTargets([2074], [49]);
        context.SetRunMode(AutomatorRunMode.IllegalMode);

        Assert.True(context.OnlyPursuesTargets);
        Assert.True(context.PursuesFate(2074, notes));
        Assert.False(context.PursuesFate(2075, notes));
        Assert.True(context.PursuesCriticalEncounter(49, notes));
        Assert.False(context.PursuesCriticalEncounter(50, notes));
    }

    [Fact]
    public void LeavingIllegalModeClearsTheRelicTargets()
    {
        var context = new AutomatorContext();
        context.SetRelicTargets([2074], [49], "Reliquary");
        context.SetRunMode(AutomatorRunMode.IllegalMode);
        Assert.Equal("Reliquary", context.StartedBy);
        context.SetRunMode(AutomatorRunMode.Off);

        Assert.False(context.HasRelicTargets);
        Assert.False(context.OnlyPursuesTargets);
        Assert.Null(context.StartedBy);
        Assert.True(context.PursuesFate(2075, new NotesWantEverything()));
    }

    [Fact]
    public void TurningOffWhileAlreadyOffStillClearsTheRelicTargets()
    {
        var context = new AutomatorContext();
        context.SetRelicTargets([2074], [49]);
        context.SetRunMode(AutomatorRunMode.Off);

        Assert.False(context.HasRelicTargets);
    }
}
