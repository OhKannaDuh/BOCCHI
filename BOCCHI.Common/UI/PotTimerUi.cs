using BOCCHI.Common.Data.Zones;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Ocelot.Services.Translation;
using Ocelot.Windows;
using XIVFate = Lumina.Excel.Sheets.Fate;

namespace BOCCHI.Common.UI;

public static class PotTimerUi
{
    public readonly record struct NextPot(string Clock, string Name, string Detail, bool Here);

    public static IEnumerable<NextPot> NextPots(
        IPotCycleTracker potCycle,
        IZoneProvider zones,
        IDataManager data,
        ITranslator<MainWindow> translator)
    {
        ExcelSheet<XIVFate> sheet = data.GetExcelSheet<XIVFate>();
        ushort territory = zones.GetZone().TerritoryType;
        foreach (PotCycleSnapshot snap in ShownCycles(potCycle, zones).Where(c => c is { CurrentActivePotFateId: 0, HasPredictedNextPot: true }))
        {
            bool here = snap.TerritoryTypeId == territory;
            string next = GeoLabel(snap.PredictedNextPotFateId, translator) is { } side
                ? translator.T(".pot_timer.next_side", ("side", side))
                : translator.T(".pot_timer.next");
            yield return new NextPot(
                FormatClock(Remaining(snap)),
                FateName(sheet, snap.PredictedNextPotFateId),
                here ? next : ZoneLabel(snap.TerritoryTypeId, translator),
                here);
        }
    }

    public static bool ActiveHere(IPotCycleTracker potCycle, IZoneProvider zones) =>
        potCycle.KnownCycles.Any(c => c.TerritoryTypeId == zones.GetZone().TerritoryType && c.CurrentActivePotFateId != 0);

    // Other zones are not refreshed, so they only show a countdown that is still running.
    private static IReadOnlyList<PotCycleSnapshot> ShownCycles(IPotCycleTracker potCycle, IZoneProvider zones)
    {
        ushort territory = zones.GetZone().TerritoryType;
        return potCycle.KnownCycles
            .Where(c => c.TerritoryTypeId == territory
                || (c.CurrentActivePotFateId == 0 && c.HasPredictedNextPot && c.PredictedNextSpawnAt > DateTimeOffset.UtcNow))
            .OrderBy(c => c.TerritoryTypeId != territory)
            .ToList();
    }

    public static string? FormatCompact(
        IPotCycleTracker potCycle,
        IZoneProvider zones,
        ITranslator<MainWindow> translator)
    {
        IReadOnlyList<PotCycleSnapshot> known = ShownCycles(potCycle, zones);
        if (known.Count == 0)
        {
            return null;
        }

        List<string> parts = [];
        foreach (PotCycleSnapshot snap in known)
        {
            string zone = ZoneShort(snap.TerritoryTypeId, translator);
            if (snap.CurrentActivePotFateId != 0)
            {
                string active = GeoShort(snap.CurrentActivePotFateId, translator) is { } geo
                    ? $"{zone} {geo} {translator.T(".pot_timer.chip_active")}"
                    : $"{zone} {translator.T(".pot_timer.chip_active")}";
                parts.Add(active);
                continue;
            }

            if (!snap.HasPredictedNextPot)
            {
                continue;
            }

            string next = GeoShort(snap.PredictedNextPotFateId, translator) is { } nextGeo
                ? $"{zone} {nextGeo} {FormatClock(Remaining(snap))}"
                : $"{zone} {FormatClock(Remaining(snap))}";
            parts.Add(next);
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private static TimeSpan Remaining(PotCycleSnapshot snap)
    {
        TimeSpan remaining = snap.PredictedNextSpawnAt - DateTimeOffset.UtcNow;
        return remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
    }

    private static string ZoneLabel(ushort territoryTypeId, ITranslator<MainWindow> translator) =>
        (ZoneId)territoryTypeId switch
        {
            ZoneId.SouthHorn => translator.T(".pot_timer.south_horn"),
            ZoneId.NorthHorn => translator.T(".pot_timer.north_horn"),
            _ => $"#{territoryTypeId}",
        };

    private static string ZoneShort(ushort territoryTypeId, ITranslator<MainWindow> translator) =>
        (ZoneId)territoryTypeId switch
        {
            ZoneId.SouthHorn => translator.T(".pot_timer.south_horn_short"),
            ZoneId.NorthHorn => translator.T(".pot_timer.north_horn_short"),
            _ => $"#{territoryTypeId}",
        };

    private static string FateName(ExcelSheet<XIVFate> sheet, int fateId)
    {
        try
        {
            string name = sheet.GetRow((uint)fateId).Name.ToString();
            return string.IsNullOrWhiteSpace(name) ? $"#{fateId}" : name;
        }
        catch
        {
            return $"#{fateId}";
        }
    }

    private static string? GeoLabel(int fateId, ITranslator<MainWindow> translator) =>
        PotFateGeography.TryGetSide(fateId, out PotFateGeography.Side side)
            ? side switch
            {
                PotFateGeography.Side.North => translator.T(".pot_timer.geo_north"),
                PotFateGeography.Side.South => translator.T(".pot_timer.geo_south"),
                _ => null,
            }
            : null;

    private static string? GeoShort(int fateId, ITranslator<MainWindow> translator) =>
        PotFateGeography.TryGetSide(fateId, out PotFateGeography.Side side)
            ? side switch
            {
                PotFateGeography.Side.North => translator.T(".pot_timer.geo_north_short"),
                PotFateGeography.Side.South => translator.T(".pot_timer.geo_south_short"),
                _ => null,
            }
            : null;

    public static string FormatClock(TimeSpan value)
    {
        if (value.TotalHours >= 1)
        {
            return $"{(int)value.TotalHours}:{value.Minutes:D2}:{value.Seconds:D2}";
        }

        return $"{value.Minutes:D2}:{value.Seconds:D2}";
    }
}
