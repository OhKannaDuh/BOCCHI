using System.Text;
using System.Text.RegularExpressions;

namespace BOCCHI.Services.Logging;

// Adapted from WrathCombo's DebugFile.GetLastLogs.
public static class DalamudLog
{
    private static readonly Regex Header = new(@"^(\d{4}-\d{2}-\d{2} )?\d{2}:\d{2}:\d{2}\.\d{3}", RegexOptions.Compiled);

    private static readonly string[] Noise =
    [
        "[vnavmesh] Legacy mode is now",
        "[vnavmesh] BGPart:",
        "[EzIPC Subscriber] Attempting to assign IPC method",
    ];

    public static readonly string[] Files = ["dalamud.old.log", "dalamud.log"];

    // Keeps a chatty combat plugin from pushing BOCCHI's own lines out of the zip.
    public const int HelperEntries = 2000;

    // XIVLauncher writes dalamud.log next to pluginConfigs; XIVLauncher.Core (Linux, Steam Deck) writes it to logs/.
    public static string? FindFolder(string? root, Func<string, bool> exists) =>
        root == null ? null : new[] { root, Path.Combine(root, "logs") }.FirstOrDefault(x => exists(Path.Combine(x, "dalamud.log")));

    // Dalamud's file sink has a 100 MB limit and no rollover: past it nothing more is written.
    public static bool IsFull(string path) => File.Exists(path) && new FileInfo(path).Length >= 100L * 1024 * 1024;

    public static List<string> Read(string path, IReadOnlyCollection<string> plugins, IReadOnlyCollection<string> helpers)
    {
        // Dalamud keeps the file open for writing.
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream, Encoding.UTF8);
        return Filter(Lines(reader), plugins, helpers);
    }

    private static IEnumerable<string> Lines(StreamReader reader)
    {
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    public static List<string> Filter(IEnumerable<string> lines, IReadOnlyCollection<string> plugins, IReadOnlyCollection<string>? helpers = null)
    {
        List<(StringBuilder Text, string? Helper)> entries = [];
        StringBuilder? current = null;
        foreach (string line in lines)
        {
            if (Header.IsMatch(line))
            {
                current = null;
                if (Noise.Any(x => line.Contains(x, StringComparison.Ordinal)))
                {
                    continue;
                }

                string? helper = null;
                if (Tagged(line, plugins) || !Chatty(line) && (helper = helpers?.FirstOrDefault(x => Tagged(line, [x]))) != null)
                {
                    current = new StringBuilder(line);
                    entries.Add((current, helper));
                }
            }
            else if (current != null && line.Length > 0)
            {
                current.Append('\n').Append(line);
            }
        }

        Dictionary<string, int> kept = [];
        List<string> result = [];
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            if (entries[i].Helper is { } helper && (kept[helper] = kept.GetValueOrDefault(helper) + 1) > HelperEntries)
            {
                continue;
            }

            result.Add(entries[i].Text.ToString());
        }

        result.Reverse();
        return result;
    }

    // Wrath writes thousands of verbose lines, which would push the reason it stopped out of the kept entries.
    private static bool Chatty(string line) => line.Contains(" [VRB] ", StringComparison.Ordinal);

    // Dalamud's own load and unload errors for a plugin are tagged LocalPlugin.
    private static bool Tagged(string line, IReadOnlyCollection<string> plugins) =>
        plugins.Any(x => line.Contains($"[{x}]", StringComparison.Ordinal)
                         || line.Contains("[LocalPlugin]", StringComparison.Ordinal) && line.Contains(x, StringComparison.Ordinal));
}
