using BOCCHI.Common.Data.OccultCrescent;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace BOCCHI.Common.Data.SupportJobs;

public static class SupportJobTreasureSight
{
    public static byte RequiredFreelancerLevel => PhantomActions.TreasuresightUnlockLevel;

    public static bool CanCast(ISupportJobFactory supportJobs) =>
        supportJobs.Create(SupportJobId.PhantomFreelancer).Level >= RequiredFreelancerLevel;

    // Holy Cannon, Silver Cannon and others share this cooldown, and it keeps running after a job change.
    public static unsafe bool OnCooldown =>
        ActionManager.Instance()->IsRecastTimerActive(ActionType.Action, PhantomActions.OccultTreasuresight);
}
