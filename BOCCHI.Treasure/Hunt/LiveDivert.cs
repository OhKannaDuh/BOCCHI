namespace BOCCHI.Treasure.Hunt;

public static class LiveDivert
{
    public static bool IsWorthIt(bool currentIsLive, float liveDistance, float currentDistance) =>
        !currentIsLive || liveDistance + HuntDistances.NearbyLiveDivertClearAdvantage < currentDistance;

    public static bool MayReturnTo(uint spot, IReadOnlySet<uint> left, IReadOnlySet<uint> done) =>
        !left.Contains(spot) || done.Contains(spot);

    // The spot the hunt switched to must stay first whatever the rebuild filters, or it switches again on the next check.
    public static List<uint> RouteStart(IEnumerable<uint> live, uint? divertTarget, Func<uint, bool>? keep = null)
    {
        List<uint> start = keep == null ? [.. live] : live.Where(keep).ToList();
        if (divertTarget is uint target)
        {
            start.Remove(target);
            start.Insert(0, target);
        }

        return start;
    }

    public static IEnumerable<T> StartingAt<T>(IReadOnlyList<T> order, T first)
    {
        int at = order.ToList().IndexOf(first);
        return at <= 0 ? order : order.Skip(at).Concat(order.Take(at));
    }
}
