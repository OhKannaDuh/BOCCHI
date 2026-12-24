using System.Text.RegularExpressions;
using BOCCHI.Common.Config;
using BOCCHI.Common.Config.Migrations;
using Newtonsoft.Json.Linq;
using Xunit;

namespace BOCCHI.Tests;

public class ConfigMigrationTests
{
    private static readonly IMigrator[] Migrators = typeof(IMigrator).Assembly
        .GetTypes()
        .Where(t => typeof(IMigrator).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false })
        .Select(t => (IMigrator)Activator.CreateInstance(t)!)
        .OrderBy(m => m.FromVersion)
        .ToArray();

    private static readonly int CurrentVersion =
        int.Parse(Regex.Match(RepoFile("BOCCHI", "Config", "Configuration.cs"), @"CurrentVersion\s*=\s*(\d+)").Groups[1].Value);

    private static string RepoFile(params string[] parts)
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "BOCCHI.slnx")))
        {
            dir = dir.Parent;
        }

        return File.ReadAllText(Path.Combine([dir!.FullName, .. parts]));
    }

    [Fact]
    public void Every_version_has_one_step_up_to_current()
    {
        Assert.Equal(Enumerable.Range(1, CurrentVersion - 1), Migrators.Select(m => m.FromVersion));
        Assert.All(Migrators, m => Assert.Equal(m.FromVersion + 1, m.ToVersion));
    }

    [Fact]
    public void Plugin_registers_every_migrator()
    {
        IEnumerable<string> registered = Regex
            .Matches(RepoFile("BOCCHI", "Config", "ConfigMigrator.cs"), @"new (ConfigMigratorV\d+ToV\d+)\(\)")
            .Select(m => m.Groups[1].Value);

        Assert.Equal(Migrators.Select(m => m.GetType().Name).Order(), registered.Order());
    }

    public static TheoryData<int> StartVersions() => new(Enumerable.Range(1, CurrentVersion - 1));

    [Theory]
    [MemberData(nameof(StartVersions))]
    public void A_config_with_missing_sections_migrates_to_current(int startVersion)
    {
        ConfigurationMigrationResolver resolver = new(Migrators);
        JObject config = new() { ["Version"] = startVersion };

        int version = startVersion;
        while (version < CurrentVersion)
        {
            IMigrator? migrator = resolver.Resolve(version);
            Assert.NotNull(migrator);
            config = migrator.Migrate(config);
            int next = config["Version"]?.Value<int>() ?? 1;
            Assert.True(next > version, $"migrator from {version} did not raise Version");
            version = next;
        }

        Assert.Equal(CurrentVersion, version);
    }

    [Fact]
    public void OldSettingsKeepTheirValuesThroughEveryMigration()
    {
        JObject config = JObject.Parse("""
            { "Version": 1, "ExpConfig": { "Enabled": false }, "CurrencyConfig": { "Enabled": false },
              "BuffConfig": { "Enabled": true, "ApplyRomeosBallad": true,
                "ApplyEnduringFortitude": true, "ReapplyThreshold": 37 } }
            """);
        ConfigurationMigrationResolver resolver = new(Migrators);
        int newest = Migrators.Max(m => m.ToVersion);
        while (config["Version"]!.Value<int>() < newest)
        {
            IMigrator? migrator = resolver.Resolve(config["Version"]!.Value<int>());
            Assert.NotNull(migrator);
            config = migrator.Migrate(config);
            Assert.Equal(migrator.ToVersion, config["Version"]!.Value<int>());
        }

        Assert.Equal(newest, config["Version"]!.Value<int>());
        Assert.False(config.SelectToken("UIConfig.ShowExperienceTracker")!.Value<bool>());
        Assert.False(config.SelectToken("UIConfig.ShowCurrencyTracker")!.Value<bool>());
        Assert.True(config.SelectToken("BuffConfig.ShouldAutomateBuffs")!.Value<bool>());
        Assert.True(config.SelectToken("BuffConfig.ApplyRomeosBallad")!.Value<bool>());
        Assert.True(config.SelectToken("BuffConfig.ApplyEnduringFortitude")!.Value<bool>());
        Assert.Equal(37, config.SelectToken("BuffConfig.ReapplyThreshold")!.Value<int>());
    }

    [Fact]
    public void MergedUiSwitchesKeepWhatYouHadOn()
    {
        JObject old = JObject.Parse("""
            { "Version": 24, "UIConfig": { "ShowExperienceTrackerGraph": false, "ShowCurrencyTrackerGraph": true,
              "ShowDemiatmaDrops": false, "ShowNoteDrops": false, "ShowSoulShardDrops": false } }
            """);

        JObject ui = (JObject)new ConfigMigratorV24ToV25().Migrate(old)["UIConfig"]!;

        Assert.True(ui["ShowTrackerGraphs"]!.Value<bool>());
        Assert.False(ui["ShowRewardIcons"]!.Value<bool>());
        Assert.Null(ui["ShowCurrencyTrackerGraph"]);
    }

    [Fact]
    public void MovedIllegalModeSwitchesKeepWhatYouHad()
    {
        JObject old = JObject.Parse("""
            { "Version": 25, "AutomatorConfig": { "ShouldDoFates": true },
              "MovementConfig": { "PreferReturnOverShardWalk": true },
              "PotsConfig": { "PotSpawnLeadMinutes": 4, "ShouldFarmRerollPotChests": false },
              "CombatMovementConfig": {} }
            """);

        JObject migrated = new ConfigMigratorV25ToV26().Migrate(old);

        Assert.True(migrated.SelectToken("AutomatorConfig.PreferReturnOverShardWalk")!.Value<bool>());
        Assert.False(migrated.SelectToken("AutomatorConfig.ShouldFarmRerollPotChests")!.Value<bool>());
        Assert.Equal(4, migrated.SelectToken("PotsConfig.PotSpawnLeadMinutes")!.Value<int>());
        Assert.Null(migrated.SelectToken("PotsConfig.ShouldFarmRerollPotChests"));
        Assert.Null(migrated["MovementConfig"]);
        Assert.Null(migrated["CombatMovementConfig"]);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 4)]
    public void LanguageMovesToTheNewNumbersAndEnglishBecomesAutomatic(int old, int expected)
    {
        JObject config = JObject.Parse($$"""{ "Version": 26, "UIConfig": { "Language": {{old}} } }""");

        JObject migrated = new ConfigMigratorV26ToV27().Migrate(config);

        Assert.Equal(expected, migrated.SelectToken("UIConfig.Language")!.Value<int>());
    }

    [Theory]
    [InlineData(0, CombatAutorotation.None)]
    [InlineData(1, CombatAutorotation.WrathCombo)]
    [InlineData(2, CombatAutorotation.WrathCombo)]
    [InlineData(3, CombatAutorotation.BossMod)]
    [InlineData(4, CombatAutorotation.BossMod)]
    public void RemovedCombatPluginsMoveToOneThatStillWorks(int old, CombatAutorotation expected)
    {
        JObject config = JObject.Parse($$"""{ "Version": 27, "AutomatorConfig": { "CombatAutorotation": {{old}} } }""");

        JObject migrated = new ConfigMigratorV27ToV28().Migrate(config);

        Assert.Equal((int)expected, migrated.SelectToken("AutomatorConfig.CombatAutorotation")!.Value<int>());
    }
}
