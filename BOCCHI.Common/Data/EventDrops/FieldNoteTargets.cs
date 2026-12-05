using BOCCHI.Common.Data.Zones;
using System.Numerics;

namespace BOCCHI.Common.Data.EventDrops;

public static class FieldNoteTargets
{
    public readonly record struct Entry(
        uint MkdLoreId,
        string SourceKey,
        bool DisplayOnly,
        MonsterNote? Note,
        IReadOnlyList<uint> FateIds,
        IReadOnlyList<uint> CriticalEncounterIds,
        Vector3? WorldPosition = null);

    private static Entry Survey(uint mkdLoreId, Vector3 world) =>
        new(mkdLoreId, "survey_point", true, null, [], [], world);

    private static readonly Entry[] SouthHorn =
    [
        // FATE / CE (Illegal Mode can pursue)
        new(11, "persistent_pots", false, MonsterNote.PersistentPots, [1976, 1977], []),
        new(16, "black_regiment", false, MonsterNote.BlackChocobos, [], [34]),
        new(17, "the_unbridled", false, MonsterNote.CrescentBerserker, [], [35]),
        new(20, "calamity_bound", false, MonsterNote.CloisterDemon, [], [37]),
        new(14, "from_times_bygone", false, MonsterNote.MythicIdol, [], [39]),
        new(10, "shark_attack", false, MonsterNote.NymianPotaladus, [], [41]),
        new(8, "cursed_concern", false, MonsterNote.TradeTortoise, [], [45]),

        // Open-world survey points
        Survey(5, new(857f, 73.18f, -692f)), // Expedition Base Camp
        Survey(7, new(491.9f, 96f, -222.52f)), // Lost Citadel
        Survey(9, new(-61.66f, 30.95f, -459.65f)), // Vanishing Slope
        Survey(12, new(89.89f, 125f, 3.98f)), // Heathcliff
        Survey(13, new(-564.02f, 121.29f, 53.97f)), // Fell Warren
        Survey(15, new(140.34f, 66.9f, 570.24f)), // Shadowed City
        Survey(18, new(-145.01f, 73.98f, 619.99f)), // Eldergrowth
        Survey(19, new(-291.71f, 95.64f, 404.9f)), // Abandoned Ascent
        Survey(21, new(757.99f, 70.3f, 614.07f)), // Silent Streets
        Survey(22, new(726.01f, 120f, 59.86f)), // Ancient Stoneworks
        Survey(23, new(-885.01f, 3.8f, -782.01f)), // Wanderer's Haven
        Survey(24, new(-635.07f, 203f, 717.95f)), // Brazier

        // Forked Tower: Blood (checklist only)
        new(26, "forked_tower_blood", true, MonsterNote.DemonTablet, [], []),
        new(27, "forked_tower_blood", true, MonsterNote.DeadStars, [], []),
        new(28, "forked_tower_blood", true, MonsterNote.MarbleDragon, [], []),
        new(29, "forked_tower_blood", true, MonsterNote.Magitaur, [], []),
        new(30, "forked_tower_blood", true, null, [], []), // Secluded Stacks (inside tower)
    ];

    private static readonly Entry[] NorthHorn =
    [
        // FATE / CE
        new(11, "persistent_pots_nh", false, MonsterNote.PersistentPots, [2072, 2073], []),
        new(53, "doubled_trouble", false, MonsterNote.ConjuredCalofisteri, [], [50]),
        new(50, "quarried_away", false, MonsterNote.AlabasterBlade, [], [51]),
        new(33, "forbidden_folios", false, MonsterNote.Arbatel, [], [52]),
        new(48, "cursed_resurgence", false, MonsterNote.ClaretDragon, [], [53]),
        new(35, "imbalanced_diet", false, MonsterNote.Algol, [], [54]),
        new(42, "dark_artistry", false, MonsterNote.PhantomNecromancer, [], [57]),
        new(41, "appalling_behavior", false, MonsterNote.Pallmagia, [], [59]),
        new(34, "tiny_terror", false, MonsterNote.TinyMage, [], [60]),
        new(44, "lost_on_the_wind", false, MonsterNote.Abductor, [], [61]),
        new(38, "accept_no_imitators", false, MonsterNote.Metamorph, [], [63]),

        // Open-world survey points
        Survey(31, new(880f, 259.99f, 830f)), // North Horn Base Camp
        Survey(32, new(756f, 130f, 511f)), // Crown of Karnak
        Survey(36, new(311f, -0.3f, 242f)), // Shadowdeep
        Survey(37, new(917f, 54f, 57f)), // Labyrinth of the Damned
        Survey(39, new(278f, 143f, -360.6f)), // Panoptical Pillar
        Survey(40, new(940f, 97.06f, -898f)), // Sinking Sanctuary
        Survey(43, new(-196f, 70f, -813f)), // Marrowood
        Survey(45, new(-514f, 159.36f, 869f)), // Suspended Masonry
        Survey(46, new(-837.14f, 160.03f, 743.29f)), // Windward Watch
        Survey(47, new(-906f, 114f, 150f)), // Shrine of Spheres
        Survey(49, new(-700.46f, 41.94f, -370.44f)), // Moldering Streets
        Survey(51, new(-876f, -48.86f, -903f)), // Moldering Lake
        Survey(52, new(-8f, 2.26f, -88f)), // Unhallowed Hamlet
        Survey(54, new(62f, -141.39f, 124f)), // Dark Territory

        // Forked Tower: Magic
        new(55, "forked_tower_magic", true, MonsterNote.TwoHeadedAevis, [], []),
        new(56, "forked_tower_magic", true, MonsterNote.SwordDancer, [], []),
        new(57, "forked_tower_magic", true, MonsterNote.Necrophobia, [], []),
        new(58, "forked_tower_magic", true, MonsterNote.Index, [], []),
        new(60, "forked_tower_magic", true, null, [], []), // Concealed Collection
    ];

    public static IReadOnlyList<Entry> ChecklistFor(ZoneId zoneId) =>
        zoneId switch
        {
            ZoneId.SouthHorn => SouthHorn,
            ZoneId.NorthHorn => NorthHorn,
            _ => [],
        };

    public static bool TryGetNoteForFate(uint fateId, out MonsterNote note) =>
        OccultEventDrops.TryGetNoteForFate(fateId, out note);

    public static bool TryGetNoteForCriticalEncounter(uint encounterId, out MonsterNote note) =>
        OccultEventDrops.TryGetNoteForCriticalEncounter(encounterId, out note);

    public static bool TryGetDropsForFate(ZoneId zoneId, uint fateId, out EventDropInfo drops) =>
        OccultEventDrops.TryGetFate(zoneId, fateId, out drops);

    public static bool TryGetDropsForCriticalEncounter(ZoneId zoneId, uint encounterId, out EventDropInfo drops) =>
        OccultEventDrops.TryGetCriticalEncounter(zoneId, encounterId, out drops);
}
