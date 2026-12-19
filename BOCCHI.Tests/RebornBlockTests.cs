using BOCCHI.Common.Config;
using BOCCHI.Services;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using Ocelot.Ipc.BossMod;
using Ocelot.Services.PluginStatus;
using Ocelot.Services.Translation;
using Ocelot.Windows;
using Xunit;

namespace BOCCHI.Tests;

public class RebornBlockTests
{
    private static IPluginStatus Loaded(params string[] plugins) =>
        StandIn.For<IPluginStatus>(s => s.Answers("IsLoaded", args => plugins.Contains((string)args[0]!)));

    private static T Ready<T>() where T : class => StandIn.For<T>(s => s.Answers("HasFunction", true));

    [Theory]
    [InlineData(true, "BossMod")]
    [InlineData(false, "BossModReborn")]
    [InlineData(false, "BossMod", "BossModReborn")]
    [InlineData(false)]
    public void BossModCallsOnlyReachBossMod(bool expected, params string[] plugins)
    {
        Queue<object> subscribers = new(
        [
            Ready<ICallGateSubscriber<string, bool, bool>>(),
            Ready<ICallGateSubscriber<string, string?>>(),
            Ready<ICallGateSubscriber<string, bool>>(),
            Ready<ICallGateSubscriber<string, bool>>(),
            Ready<ICallGateSubscriber<bool>>(),
            Ready<ICallGateSubscriber<string?>>(),
            Ready<ICallGateSubscriber<string, bool>>(),
            Ready<ICallGateSubscriber<string, bool>>(),
            Ready<ICallGateSubscriber<string, string, string, string, bool>>(),
            Ready<ICallGateSubscriber<string, bool>>(),
        ]);
        IDalamudPluginInterface plugin = StandIn.For<IDalamudPluginInterface>(s => s.Answers("GetIpcSubscriber", _ => subscribers.Dequeue()));

        Assert.Equal(expected, new BossModIpc(plugin, Loaded(plugins)).IsAvailable);
    }

    [Theory]
    [InlineData(CombatAutorotation.WrathCombo)]
    [InlineData(CombatAutorotation.BossMod)]
    public void CombatIsRefusedWhileRebornIsLoaded(CombatAutorotation combat)
    {
        List<string> errors = [];

        Assert.False(CombatAutorotationSetup.ValidatePlugins(combat, Loaded("WrathCombo", "BossMod", "BossModReborn"), (key, _) => errors.Add(key)));
        Assert.Equal(["reborn_loaded"], errors);
        Assert.True(CombatAutorotationSetup.ValidatePlugins(combat, Loaded("WrathCombo", "BossMod"), (key, _) => errors.Add(key)));
        Assert.Single(errors);
    }

    [Theory]
    [InlineData(true, "BossMod", "BossModReborn")]
    [InlineData(false, "BossMod")]
    public void StartingAModeSaysWhyRebornBlocksIt(bool blocked, params string[] plugins)
    {
        IChatGui chat = StandIn.For<IChatGui>();
        AutomationModeGuard guard = new(
            null!, null!, null!, null!, null!, new AutomatorConfig(), null!, null!, null!,
            Loaded(plugins), null!, chat, new UIConfig(),
            StandIn.For<ITranslator<MainWindow>>(s => s.Answers("T", "reason")), null!);

        Assert.Equal(blocked, guard.RebornBlocksStart());
        Assert.Equal(blocked ? ["PrintError"] : [], ((StandIn)(object)chat).Calls);
    }
}
