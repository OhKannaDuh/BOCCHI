using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using BOCCHI.Common;
using BOCCHI.Common.Config;
using BOCCHI.Common.Services.Logging;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Ocelot.Services.ClientState;
using Ocelot.Services.Logger;
using Ocelot.Services.Translation;

namespace BOCCHI.Services.Logging;

public sealed class BocchiReport
(
    IBocchiLogBuffer buffer,
    IBocchiLogDiagnostics diagnostics,
    IConfiguration configuration,
    AutomatorConfig automatorConfig,
    IObjectTable objects,
    IClient client,
    IDalamudPluginInterface plugin,
    IFramework framework,
    IChatGui chat,
    UIConfig uiConfig,
    ITranslator<LogsWindow> translator,
    ILogger<BocchiReport> logger
) : IBocchiReport
{
    private const int ReportsKept = 10;

    private static readonly string[] AlwaysLogged = ["BOCCHI", "MappingTheRealm"];

    private int saving;

    public void Save()
    {
        if (Interlocked.Exchange(ref saving, 1) == 1)
        {
            return;
        }

        try
        {
            List<string> settings = ReportText.ChangedSettings(configuration);
            string header = diagnostics.BuildHeader()
                            + (settings.Count == 0 ? "Settings: all default\n" : "Settings changed:\n  " + string.Join("\n  ", settings) + "\n");
            string bocchiLog = buffer.FormatAll(string.Empty);
            string? combatPlugin = automatorConfig.CombatAutorotation.RequiredPlugin();
            ulong contentId = client.LocalContentId;
            string[] hidden =
            [
                objects.LocalPlayer?.Name.TextValue ?? string.Empty,
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.UserName,
            ];

            // Reading dalamud.log on the game thread would freeze the game.
            Task.Run(() => Write(header, bocchiLog, combatPlugin, contentId == 0 ? null : contentId.ToString(CultureInfo.InvariantCulture), hidden));
        }
        catch
        {
            Interlocked.Exchange(ref saving, 0);
            throw;
        }
    }

    private async Task Write(string header, string bocchiLog, string? combatPlugin, string? contentId, string[] hidden)
    {
        try
        {
            DirectoryInfo folder = plugin.ConfigDirectory.CreateSubdirectory("reports");
            string file = Path.Combine(folder.FullName, string.Create(CultureInfo.InvariantCulture, $"BOCCHI-{DateTime.Now:yyyy-MM-dd-HHmmss}.zip"));
            using (ZipArchive zip = ZipFile.Open(file, ZipArchiveMode.Create))
            {
                AddText(zip, "report.txt", ReportText.Scrub(header, hidden));
                AddText(zip, "bocchi.log", ReportText.Scrub(bocchiLog, hidden));
                AddText(zip, "dalamud-bocchi.log", ReportText.Scrub(DalamudLines(combatPlugin), hidden));
                if (TravelSettings(contentId) is { } travel)
                {
                    AddText(zip, "mappingtherealm-settings.txt", travel);
                }
            }

            foreach (FileInfo old in folder.GetFiles("BOCCHI-*.zip").OrderByDescending(x => x.Name, StringComparer.Ordinal).Skip(ReportsKept))
            {
                old.Delete();
            }

            await framework.RunOnFrameworkThread(() => BocchiChat.Print(chat, uiConfig, translator.T(".report_saved", ("path", file))));
            OpenFolder(file);
        }
        catch (Exception ex)
        {
            logger.Warning(ex, "Could not write the report zip");
            await framework.RunOnFrameworkThread(() => BocchiChat.Print(chat, uiConfig, translator.T(".report_failed")));
        }
        finally
        {
            Interlocked.Exchange(ref saving, 0);
        }
    }

    private string DalamudLines(string? combatPlugin)
    {
        string? root = DalamudLog.FindFolder(plugin.ConfigDirectory.Parent?.Parent?.FullName, File.Exists);
        if (root == null)
        {
            return "No dalamud.log was found; bocchi.log has BOCCHI's own lines.";
        }

        string[] helpers = combatPlugin == null ? [] : [combatPlugin];
        List<string> lines = [.. DalamudLog.Files.Select(x => Path.Combine(root, x)).Where(File.Exists).SelectMany(x => DalamudLog.Read(x, AlwaysLogged, helpers))];
        if (DalamudLog.IsFull(Path.Combine(root, "dalamud.log")))
        {
            lines.Insert(0, "dalamud.log reached Dalamud's 100 MB limit and stopped growing, so recent lines are missing; bocchi.log has BOCCHI's own. Restarting the game starts a new log.");
        }

        return string.Join('\n', lines);
    }

    private string? TravelSettings(string? contentId)
    {
        try
        {
            string folder = plugin.ConfigDirectory.Parent?.FullName ?? string.Empty;
            string path = Path.Combine(folder, "MappingTheRealm.json");
            if (!File.Exists(path))
            {
                return null;
            }

            string? character = ulong.TryParse(contentId, CultureInfo.InvariantCulture, out ulong id)
                ? Path.Combine(folder, "MappingTheRealm", "Navigation", string.Create(CultureInfo.InvariantCulture, $"world-travel-{id:X16}.json"))
                : null;
            return ReportText.TravelSettings(ReadShared(path), File.Exists(character) ? ReadShared(character) : null);
        }
        catch (Exception ex)
        {
            logger.Warning(ex, "Could not read MappingTheRealm's settings for the report");
            return null;
        }
    }

    private static string ReadShared(string path)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    private void OpenFolder(string file)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            logger.Warning(ex, "Could not open the reports folder");
        }
    }

    private static void AddText(ZipArchive zip, string name, string text)
    {
        using StreamWriter writer = new(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(text);
    }
}
