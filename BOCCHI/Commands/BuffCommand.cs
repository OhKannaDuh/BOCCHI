using BOCCHI.Buff.Services;
using Dalamud.Plugin.Services;
using Ocelot.Services.Commands;
using Ocelot.Services.Translation;

namespace BOCCHI.Commands;

public class BuffCommand(IBuffRunner buffs, IChatGui chat, ITranslator<BuffCommand> translator) : OcelotCommand(translator)
{
    private readonly ITranslator<BuffCommand> translator = translator;

    public override string Command => "buff";

    public override List<string> Aliases => [];

    public override void Execute(CommandContext context)
    {
        if (buffs.IsRunning)
        {
            buffs.Stop();
            chat.Print(translator.T(".stopped"));
            return;
        }

        if (!buffs.CanStart)
        {
            chat.PrintError(buffs.DisabledReason is { } reason
                ? translator.T($"windows.main.buffs.disabled.{reason}")
                : translator.T(".cannot_start"));
            return;
        }

        buffs.Start();
        chat.Print(translator.T(".queued"));
    }
}
