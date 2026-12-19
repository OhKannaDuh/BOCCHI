using BOCCHI.Common.Config;

namespace BOCCHI.Automator.Services;

public static class ReturnDelay
{
    public static TimeSpan Roll(AutomatorConfig config)
    {
        int maxSeconds = Math.Max(2, config.MaxRemoteIdleTimeSeconds);
        return TimeSpan.FromSeconds(Random.Shared.Next(2, maxSeconds + 1));
    }
}
