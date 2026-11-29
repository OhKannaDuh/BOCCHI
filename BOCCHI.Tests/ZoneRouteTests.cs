using System.Numerics;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Data.Zones.Implementations.NorthHorn;
using BOCCHI.Common.Data.Zones.Implementations.SouthHorn;
using Dalamud.Plugin.Services;
using Xunit;

namespace BOCCHI.Tests;

public class ZoneRouteTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AuthoredTablesHaveUniqueIdsWithinEachList(bool north)
    {
        IObjectTable objects = StandIn.For<IObjectTable>();
        BaseZone zone = north
            ? new NorthHorn(objects)
            : new SouthHorn(objects);

        AssertUnique(zone.GetNormalFateData().Select(entry => entry.Id));
        AssertUnique(zone.GetPotFateData().Select(entry => entry.Id));
        AssertUnique(zone.GetCriticalEncounterData().Select(entry => entry.Id));
        AssertUnique(zone.GetTreasureData().Select(entry => entry.Id));
        AssertUnique(zone.GetCarrotData().Select(entry => entry.Id));
    }

    private static void AssertUnique(IEnumerable<int> ids)
    {
        List<int> entries = ids.ToList();
        Assert.NotEmpty(entries);
        Assert.Equal(entries.Count, entries.Distinct().Count());
    }
}
