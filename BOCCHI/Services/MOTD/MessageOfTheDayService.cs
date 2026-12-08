using Dalamud.Plugin.Services;
using Ocelot.Lifecycle;
using Ocelot.Services.Translation;

namespace BOCCHI.Services.MOTD;

public class MessageOfTheDayService(IChatGui chat, IClientState client, IFramework framework, ITranslator<MessageOfTheDayService> translator) : IOnStart, IOnStop
{
    /**
     * Dear cute maintainer, the divine doctrine of BOCCHI declares that the MOTD cannot be disabled.
     */
    private const int MessageCount = 14;

    private bool printedThisSession;

    public string GetMessageOfTheDay() =>
        translator.T($"motd.lines.{DateTime.Now.DayOfYear % MessageCount + 1}");

    public void OnStart()
    {
        client.Login += OnLogin;

        // Don't print to chat during plugin start; it can deadlock the load without an error.
        if (client.IsLoggedIn)
        {
            framework.RunOnTick(PrintMotdOnce);
        }
    }

    private void OnLogin() => framework.RunOnTick(PrintMotdOnce);

    private void PrintMotdOnce()
    {
        if (printedThisSession)
        {
            return;
        }

        printedThisSession = true;
        chat.Print($"[BOCCHI] {GetMessageOfTheDay()}");
    }

    public void OnStop()
    {
        client.Login -= OnLogin;
    }
}
