namespace BOCCHI.MobFarmer.Services;

public sealed class UnreachableMobWatch
{
    public const int MaxFailedRoutes = 3;

    public static readonly TimeSpan NoProgressLimit = TimeSpan.FromSeconds(30);

    private const float ProgressThreshold = 1.5f;

    private ulong mobId;

    private float bestDistance;

    private DateTime progressUtc;

    private int failedRoutes;

    public void Reset() => mobId = 0;

    public bool ShouldSkip(ulong id, float distance, bool routeFailed, DateTime now)
    {
        if (mobId != id)
        {
            mobId = id;
            bestDistance = distance;
            progressUtc = now;
            failedRoutes = 0;
            return false;
        }

        if (distance < bestDistance - ProgressThreshold)
        {
            bestDistance = distance;
            progressUtc = now;
            failedRoutes = 0;
        }

        if (routeFailed)
        {
            failedRoutes++;
        }

        return failedRoutes >= MaxFailedRoutes || now - progressUtc >= NoProgressLimit;
    }
}
